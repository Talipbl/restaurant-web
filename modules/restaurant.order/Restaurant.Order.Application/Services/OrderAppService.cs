using Microsoft.AspNetCore.Authorization;
using Restaurant.Order.Dtos;
using Restaurant.Order.Entities;
using Restaurant.Order.Etos;
using Restaurant.Order.Repositories;
using Restaurant.Products.Entities;
using Restaurant.Products.Enums;
using Restaurant.Shared.Data;
using Restaurant.Shared.Enums;
using Restaurant.Shared.Organizations;
using System;
using System.Linq;
using Volo.Abp;
using Volo.Abp.Application.Dtos;
using Volo.Abp.Data;
using Volo.Abp.Domain.Repositories;
using Volo.Abp.EventBus.Local;
using Volo.Abp.Users;
using OrderEntity = Restaurant.Order.Entities.Order;

namespace Restaurant.Order.Services
{
    /// <summary>
    /// bkz. REST-215 sonrası refactor - yalnızca sipariş YAŞAM DÖNGÜSÜ (CRUD/mutfak akışı/ödeme) VE
    /// diğer modüllerin (Inventory/Shared) ihtiyaç duyduğu İNCE cross-module sorgular (açık adisyon
    /// sayısı, kasa oturumu ödeme özeti) burada kalır. REST-219→229 arasında biriken salt-okunur
    /// RAPORLAMA uç noktaları IOrderReportAppService/OrderReportAppService'e taşındı (bkz. o sınıfın
    /// üstündeki açıklama) - bu dosya artık yalnızca "sipariş DEĞİŞTİREN" işlemlerden sorumludur.
    /// </summary>
    public class OrderAppService : AppService, IOrderAppService
    {
        private readonly IOrderRepository _orderRepository;
        private readonly IRepository<ProductOrganizationUnit, Guid> _productOrganizationUnitRepository;
        private readonly IRepository<Product, Guid> _productRepository;
        private readonly IRepository<ProductVariant, Guid> _productVariantRepository;
        private readonly ICurrentOrganizationUnit _currentOu;
        private readonly IDataFilter _dataFilter;
        private readonly OrderManager _orderManager;
        private readonly ILocalEventBus _localEventBus;
        private readonly ICashSessionGuard _cashSessionGuard;
        private readonly IReadOnlyRepository<Payment, Guid> _paymentRepository;
        private readonly IOpenOrderCountProvider _openOrderCountProvider;

        public OrderAppService(
            IOrderRepository orderRepository,
            IRepository<ProductOrganizationUnit, Guid> productOrganizationUnitRepository,
            IRepository<Product, Guid> productRepository,
            IRepository<ProductVariant, Guid> productVariantRepository,
            ICurrentOrganizationUnit currentOu,
            IDataFilter dataFilter,
            OrderManager orderManager,
            ILocalEventBus localEventBus,
            ICashSessionGuard cashSessionGuard,
            IReadOnlyRepository<Payment, Guid> paymentRepository,
            IOpenOrderCountProvider openOrderCountProvider)
        {
            _orderRepository = orderRepository;
            _productOrganizationUnitRepository = productOrganizationUnitRepository;
            _productRepository = productRepository;
            _productVariantRepository = productVariantRepository;
            _currentOu = currentOu;
            _dataFilter = dataFilter;
            _orderManager = orderManager;
            _localEventBus = localEventBus;
            _cashSessionGuard = cashSessionGuard;
            _paymentRepository = paymentRepository;
            _openOrderCountProvider = openOrderCountProvider;
        }

        [Authorize(Policy = OrderPermissions.Orders.View)]
        public virtual async Task<OrderDto> GetAsync(Guid id)
        {
            var order = await _orderRepository.GetAsync(id);
            return ObjectMapper.Map<OrderEntity, OrderDto>(order);
        }

        [Authorize(Policy = OrderPermissions.Orders.View)]
        public virtual async Task<PagedResultDto<OrderDto>> GetListAsync(GetOrderListDto input)
        {
            var totalCount = await _orderRepository.GetCountAsync(
                input.Status, input.ServiceType, input.Filter, input.FromDate, input.ToDate);

            var orders = await _orderRepository.GetListAsync(
                input.Status, input.ServiceType, input.Filter, input.FromDate, input.ToDate,
                input.Sorting, input.SkipCount, input.MaxResultCount);

            var dtos = orders.Select(x => ObjectMapper.Map<OrderEntity, OrderDto>(x)).ToList();
            await PopulateLineProductDetailsAsync(dtos.SelectMany(d => d.Lines).ToList());

            return new PagedResultDto<OrderDto>(totalCount, dtos);
        }

        [Authorize(Policy = OrderPermissions.Orders.Create)]
        public virtual async Task<OrderDto> CreateAsync(CreateOrderDto input)
        {
            var organizationUnitId = OrganizationUnitContextGuard.GetRequiredCurrentOrganizationUnitId(_currentOu);

            var order = await _orderManager.CreateOrderAsync(
                organizationUnitId, (ServiceType)input.ServiceType, input.TableId, (SalesChannel)input.SalesChannel);
            await _orderRepository.InsertAsync(order, autoSave: true);

            return ObjectMapper.Map<OrderEntity, OrderDto>(order);
        }

        [Authorize(Policy = OrderPermissions.Orders.Create)]
        public virtual async Task<OrderDto> UpdateServiceContextAsync(Guid id, UpdateOrderServiceContextDto input)
        {
            var order = await _orderRepository.GetAsync(id);
            await _orderManager.UpdateServiceContextAsync(order, (ServiceType)input.ServiceType, input.TableId);
            await _orderRepository.UpdateAsync(order, autoSave: true);

            return ObjectMapper.Map<OrderEntity, OrderDto>(order);
        }

        [Authorize(Policy = OrderPermissions.Orders.AddLine)]
        public virtual async Task<OrderDto> AddLineAsync(Guid id, AddOrderLineDto input)
        {
            var order = await _orderRepository.GetAsync(id);

            await EnsureProductAvailableForSaleAsync(input.ProductVariantId, order.OrganizationUnitId);

            await _orderManager.AddLineAsync(order, input.ProductVariantId, input.Quantity, input.SelectedModifierOptionIds);
            await _orderManager.RecalculateCampaignDiscountsAsync(order);
            await _orderRepository.UpdateAsync(order, autoSave: true);

            return ObjectMapper.Map<OrderEntity, OrderDto>(order);
        }

        [Authorize(Policy = OrderPermissions.Orders.RemoveLine)]
        public virtual async Task<OrderDto> RemoveLineAsync(Guid id, int lineId)
        {
            var order = await _orderRepository.GetAsync(id);

            var line = order.Lines.FirstOrDefault(x => x.Id == lineId);
            if (line == null)
            {
                throw new BusinessException(OrderErrorCodes.OrderLineNotFound)
                    .WithData("OrderId", id)
                    .WithData("LineId", lineId);
            }

            order.RemoveLine(line);
            await _orderManager.RecalculateCampaignDiscountsAsync(order);
            await _orderRepository.UpdateAsync(order, autoSave: true);

            return ObjectMapper.Map<OrderEntity, OrderDto>(order);
        }

        [Authorize(Policy = OrderPermissions.Orders.Close)]
        public virtual async Task<OrderDto> CloseAsync(Guid id)
        {
            var order = await _orderRepository.GetAsync(id);

            await _orderManager.CloseOrderAsync(order);
            await _orderRepository.UpdateAsync(order, autoSave: true);

            return ObjectMapper.Map<OrderEntity, OrderDto>(order);
        }

        [Authorize(Policy = OrderPermissions.Orders.Cancel)]
        public virtual async Task<OrderDto> CancelAsync(Guid id, CancelOrderDto input)
        {
            var order = await _orderRepository.GetAsync(id);

            var linesBecomingWaste = await _orderManager.CancelOrderAsync(order, input.WasteReason, input.WasteReasonNote);
            await _orderRepository.UpdateAsync(order, autoSave: true);

            await _localEventBus.PublishAsync(
                new OrderCancelledEto
                {
                    OrderId = order.Id,
                    OrganizationUnitId = order.OrganizationUnitId,
                    OrderNumber = order.OrderNumber,
                    CancelledAt = Clock.Now
                },
                onUnitOfWorkComplete: false);

            foreach (var line in linesBecomingWaste)
            {
                await PublishLineVoidedEventAsync(order, line);
            }

            return ObjectMapper.Map<OrderEntity, OrderDto>(order);
        }

        [Authorize(Policy = OrderPermissions.Orders.FireToKitchen)]
        public virtual async Task<OrderDto> FireLinesAsync(Guid id, OrderLineIdsDto input)
        {
            var order = await _orderRepository.GetAsync(id);

            var lines = await _orderManager.FireLinesAsync(order, input.LineIds);
            await _orderRepository.UpdateAsync(order, autoSave: true);

            await _localEventBus.PublishAsync(
                new OrderLineFiredEto
                {
                    OrderId = order.Id,
                    OrderNumber = order.OrderNumber,
                    OrganizationUnitId = order.OrganizationUnitId,
                    FiredAt = lines[0].FiredAt!.Value,
                    Lines = lines.Select(l => new FiredOrderLineEto
                    {
                        OrderLineId = l.Id,
                        ProductVariantId = l.ProductVariantId,
                        Quantity = l.Quantity,
                        SelectedModifierOptionIds = l.SelectedModifiers.Select(m => m.ModifierOptionId).ToList()
                    }).ToList()
                },
                onUnitOfWorkComplete: false);

            return ObjectMapper.Map<OrderEntity, OrderDto>(order);
        }

        [Authorize(Policy = OrderPermissions.Orders.MarkReady)]
        public virtual async Task<OrderDto> StartPreparingLinesAsync(Guid id, OrderLineIdsDto input)
        {
            var order = await _orderRepository.GetAsync(id);

            _orderManager.StartPreparingLines(order, input.LineIds);
            await _orderRepository.UpdateAsync(order, autoSave: true);

            return ObjectMapper.Map<OrderEntity, OrderDto>(order);
        }

        [Authorize(Policy = OrderPermissions.Orders.MarkReady)]
        public virtual async Task<OrderDto> MarkLinesReadyAsync(Guid id, OrderLineIdsDto input)
        {
            var order = await _orderRepository.GetAsync(id);

            _orderManager.MarkLinesReady(order, input.LineIds);
            await _orderRepository.UpdateAsync(order, autoSave: true);

            return ObjectMapper.Map<OrderEntity, OrderDto>(order);
        }

        [Authorize(Policy = OrderPermissions.Orders.MarkDelivered)]
        public virtual async Task<OrderDto> MarkLinesDeliveredAsync(Guid id, OrderLineIdsDto input)
        {
            var order = await _orderRepository.GetAsync(id);

            _orderManager.MarkLinesDelivered(order, input.LineIds);
            await _orderRepository.UpdateAsync(order, autoSave: true);

            return ObjectMapper.Map<OrderEntity, OrderDto>(order);
        }

        /// <summary>
        /// bkz. REST-200/201: mutfak gerektirmeyen ürünleri doğrudan Teslim'e geçirir. StockMode
        /// kontrolü cross-module olduğundan (Order, Product'ı bilmez) burada yapılır - domain
        /// (Order.DeliverLinesDirectly) yalnızca yapısal geçiş kuralını zorlar.
        /// </summary>
        [Authorize(Policy = OrderPermissions.Orders.DeliverDirectly)]
        public virtual async Task<OrderDto> DeliverLinesDirectlyAsync(Guid id, OrderLineIdsDto input)
        {
            var order = await _orderRepository.GetAsync(id);

            var targetLines = order.Lines.Where(l => input.LineIds.Contains(l.Id)).ToList();
            foreach (var line in targetLines)
            {
                var variant = await _productVariantRepository.GetAsync(line.ProductVariantId);
                if (variant.StockMode == ProductStockMode.Recipe)
                {
                    throw new BusinessException(OrderErrorCodes.ProductRequiresKitchenPreparation)
                        .WithData("ProductVariantId", variant.Id)
                        .WithData("LineId", line.Id);
                }
            }

            var lines = await _orderManager.DeliverLinesDirectlyAsync(order, input.LineIds);
            await _orderRepository.UpdateAsync(order, autoSave: true);

            await _localEventBus.PublishAsync(
                new OrderLineDeliveredEto
                {
                    OrderId = order.Id,
                    OrderNumber = order.OrderNumber,
                    OrganizationUnitId = order.OrganizationUnitId,
                    DeliveredAt = lines[0].FiredAt!.Value,
                    Lines = lines.Select(l => new DeliveredOrderLineEto
                    {
                        OrderLineId = l.Id,
                        ProductVariantId = l.ProductVariantId,
                        Quantity = l.Quantity,
                        SelectedModifierOptionIds = l.SelectedModifiers.Select(m => m.ModifierOptionId).ToList()
                    }).ToList()
                },
                onUnitOfWorkComplete: false);

            return ObjectMapper.Map<OrderEntity, OrderDto>(order);
        }

        [Authorize(Policy = OrderPermissions.Orders.Void)]
        public virtual async Task<OrderDto> VoidLineAsync(Guid id, int lineId)
        {
            var order = await _orderRepository.GetAsync(id);

            _orderManager.VoidLine(order, lineId);
            await _orderManager.RecalculateCampaignDiscountsAsync(order);
            await _orderRepository.UpdateAsync(order, autoSave: true);

            return ObjectMapper.Map<OrderEntity, OrderDto>(order);
        }

        [Authorize(Policy = OrderPermissions.Orders.Comp)]
        public virtual async Task<OrderDto> CompLineAsync(Guid id, int lineId)
        {
            var order = await _orderRepository.GetAsync(id);

            var line = _orderManager.CompLine(order, lineId);
            await _orderManager.RecalculateCampaignDiscountsAsync(order);
            await _orderRepository.UpdateAsync(order, autoSave: true);

            await PublishLineVoidedEventAsync(order, line);

            return ObjectMapper.Map<OrderEntity, OrderDto>(order);
        }

        [Authorize(Policy = OrderPermissions.Orders.Waste)]
        public virtual async Task<OrderDto> WasteLineAsync(Guid id, int lineId, WasteOrderLineDto input)
        {
            var order = await _orderRepository.GetAsync(id);

            var line = _orderManager.WasteLine(order, lineId, input.Reason, input.Note);
            await _orderManager.RecalculateCampaignDiscountsAsync(order);
            await _orderRepository.UpdateAsync(order, autoSave: true);

            await PublishLineVoidedEventAsync(order, line);

            return ObjectMapper.Map<OrderEntity, OrderDto>(order);
        }

        /// <summary>
        /// bkz. REST-216/217 - ödemeyi alan kullanıcı her zaman damgalanır. Nakit ödeme, çağıranın
        /// açık bir kasa oturumu YOKSA reddedilir (bkz. ICashSessionGuard); açık bir oturum varsa
        /// (ödeme tipi ne olursa olsun) POS mutabakatı için CashSessionId yine de damgalanır.
        /// </summary>
        [Authorize(Policy = OrderPermissions.Orders.TakePayment)]
        public virtual async Task<OrderDto> AddPaymentAsync(Guid id, AddPaymentDto input)
        {
            var order = await _orderRepository.GetAsync(id);

            var cashierId = CurrentUser.GetId();
            var cashSessionId = await _cashSessionGuard.GetOpenSessionIdAsync(cashierId);

            if (input.PaymentType == PaymentType.Cash && cashSessionId == null)
            {
                await _cashSessionGuard.EnsureCashSessionOpenAsync(cashierId);
            }

            order.AddPayment(input.PaymentType, input.Amount, input.Tip, Clock.Now, cashierId, cashSessionId);
            await _orderRepository.UpdateAsync(order, autoSave: true);

            return ObjectMapper.Map<OrderEntity, OrderDto>(order);
        }

        [Authorize(Policy = OrderPermissions.Orders.ApplyDiscount)]
        public virtual async Task<OrderDto> ApplyDiscountAsync(Guid id, ApplyDiscountDto input)
        {
            var order = await _orderRepository.GetAsync(id);

            order.ApplyDiscount(input.Amount);
            await _orderRepository.UpdateAsync(order, autoSave: true);

            return ObjectMapper.Map<OrderEntity, OrderDto>(order);
        }

        /// <summary>
        /// bkz. REST-208 - EnsureProductAvailableForSaleAsync ile aynı desen: OU açıkça parametre
        /// olarak geldiğinden ambient IMultiOrganizationUnit filtresi devre dışı bırakılıp tüm açık
        /// siparişler çekilip bellekte OU'ya göre sayılır (bkz. IOrderRepository.GetCountAsync'e OU
        /// parametresi yok).
        /// bkz. REST-264 - önceden [Authorize] YOKTU (OrderController'ın open-count endpoint'i de
        /// korumasızdı); gerçek sorgu mantığı OrderOpenOrderCountProvider'a taşındı (bkz. IOpenOrderCountProvider
        /// sınıf üstü açıklaması - StockCountAppService/BusinessDayAppService bu [Authorize]'ı ATLAYARAK
        /// aynı mantığa erişir, kendi izin politikalarının ARKASINDA zaten korumalı olduğundan).
        /// </summary>
        [Authorize(Policy = OrderPermissions.Orders.View)]
        public virtual Task<int> GetOpenOrderCountAsync(Guid organizationUnitId) =>
            _openOrderCountProvider.GetOpenOrderCountAsync(organizationUnitId);

        public virtual async Task<CashSessionPaymentSummaryDto> GetCashSessionPaymentSummaryAsync(Guid cashSessionId)
        {
            var payments = await _paymentRepository.GetListAsync(p => p.CashSessionId == cashSessionId);

            return new CashSessionPaymentSummaryDto
            {
                CashAmount = payments.Where(p => p.Type == PaymentType.Cash).Sum(p => p.Amount),
                CardAmount = payments.Where(p => p.Type == PaymentType.Card).Sum(p => p.Amount),
                MealCardAmount = payments.Where(p => p.Type == PaymentType.MealCard).Sum(p => p.Amount),
                OtherAmount = payments.Where(p => p.Type == PaymentType.Other).Sum(p => p.Amount),
                CashTipTotal = payments.Where(p => p.Type == PaymentType.Cash).Sum(p => p.Tip)
            };
        }

        public virtual async Task<Dictionary<Guid, CashSessionPaymentSummaryDto>> GetCashSessionPaymentSummariesAsync(List<Guid> cashSessionIds)
        {
            var payments = await _paymentRepository.GetListAsync(p => p.CashSessionId != null && cashSessionIds.Contains(p.CashSessionId!.Value));

            return payments
                .GroupBy(p => p.CashSessionId!.Value)
                .ToDictionary(g => g.Key, g => new CashSessionPaymentSummaryDto
                {
                    CashAmount = g.Where(p => p.Type == PaymentType.Cash).Sum(p => p.Amount),
                    CardAmount = g.Where(p => p.Type == PaymentType.Card).Sum(p => p.Amount),
                    MealCardAmount = g.Where(p => p.Type == PaymentType.MealCard).Sum(p => p.Amount),
                    OtherAmount = g.Where(p => p.Type == PaymentType.Other).Sum(p => p.Amount),
                    CashTipTotal = g.Where(p => p.Type == PaymentType.Cash).Sum(p => p.Tip)
                });
        }

        private async Task PublishLineVoidedEventAsync(OrderEntity order, Entities.OrderLine line)
        {
            await _localEventBus.PublishAsync(
                new OrderLineVoidedEto
                {
                    OrderId = order.Id,
                    OrderNumber = order.OrderNumber,
                    OrganizationUnitId = order.OrganizationUnitId,
                    OrderLineId = line.Id,
                    Type = line.Status,
                    WasteReason = line.WasteReason
                },
                onUnitOfWorkComplete: false);
        }

        /// <summary>
        /// Şube açıkça parametre olarak geldiğinden (order.OrganizationUnitId), ambient/current-OU'ya
        /// göre çalışan global IMultiOrganizationUnit filtresi burada bilinçli olarak devre dışı
        /// bırakılır (bkz. ProductAvailabilityAppService - aynı desen).
        /// </summary>
        private async Task EnsureProductAvailableForSaleAsync(Guid productVariantId, Guid organizationUnitId)
        {
            using (_dataFilter.Disable<IMultiOrganizationUnit>())
            {
                var link = await _productOrganizationUnitRepository.FirstOrDefaultAsync(
                    x => x.ProductVariantId == productVariantId && x.OrganizationUnitId == organizationUnitId);

                if (link is not { IsAvailableForSale: true })
                {
                    throw new BusinessException(OrderErrorCodes.ProductNotAvailableForSale)
                        .WithData("ProductVariantId", productVariantId)
                        .WithData("OrganizationUnitId", organizationUnitId);
                }
            }
        }

        /// <summary>
        /// Bir veya birden çok siparişin satırlarındaki benzersiz varyantları tek seferde çözer. KDS
        /// gibi ekranlar ürün adını ve stok modunu zaten sipariş cevabından alır; ayrıca geniş ürün
        /// lookup yüklemez. bkz. REST-221 - GetListAsync (çoklu sipariş) İÇİN kullanılır; RaporAppService
        /// tarafındaki GetReportDetailAsync AYNI mantığı (BİLEREK duplike edilmiş, bkz. o sınıftaki
        /// açıklama) kendi tarafında tutar.
        /// </summary>
        private async Task PopulateLineProductDetailsAsync(IReadOnlyCollection<OrderLineDto> lines)
        {
            var variantIds = lines
                .Select(line => line.ProductVariantId)
                .Distinct()
                .ToList();

            if (variantIds.Count == 0)
            {
                return;
            }

            var variants = (await _productVariantRepository.GetListAsync(variant => variantIds.Contains(variant.Id)))
                .ToDictionary(variant => variant.Id);
            var productIds = variants.Values.Select(variant => variant.ProductId).Distinct().ToList();
            var products = (await _productRepository.GetListAsync(product => productIds.Contains(product.Id)))
                .ToDictionary(product => product.Id);

            foreach (var line in lines)
            {
                if (!variants.TryGetValue(line.ProductVariantId, out var variant))
                {
                    continue;
                }

                line.StockMode = (int)variant.StockMode;
                if (!products.TryGetValue(variant.ProductId, out var product))
                {
                    continue;
                }

                line.ProductName = product.Name;
                line.ProductVariantName = variant.Name is null
                    ? product.Name
                    : $"{product.Name} - {variant.Name}";
            }
        }
    }
}
