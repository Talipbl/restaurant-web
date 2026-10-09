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
using Restaurant.Shared.Sync;
using System;
using System.Diagnostics;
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
        private readonly OrderOwnershipManager _orderOwnershipManager;
        private readonly OrderWriteAuthorityGuard _writeAuthorityGuard;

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
            IOpenOrderCountProvider openOrderCountProvider,
            OrderOwnershipManager orderOwnershipManager,
            OrderWriteAuthorityGuard writeAuthorityGuard)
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
            _orderOwnershipManager = orderOwnershipManager;
            _writeAuthorityGuard = writeAuthorityGuard;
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
        [SyncCommand("CreateOrder", "Order", AggregateIdFromResult = true)]
        public virtual async Task<OrderDto> CreateAsync(CreateOrderDto input)
        {
            var organizationUnitId = OrganizationUnitContextGuard.GetRequiredCurrentOrganizationUnitId(_currentOu);

            var order = await _orderManager.CreateOrderAsync(
                organizationUnitId, (ServiceType)input.ServiceType, input.TableId, (SalesChannel)input.SalesChannel);
            await _orderRepository.InsertAsync(order, autoSave: true);

            return ObjectMapper.Map<OrderEntity, OrderDto>(order);
        }

        [Authorize(Policy = OrderPermissions.Orders.Create)]
        [OrderWriteGuarded]
        [SyncCommand("UpdateServiceContext", "Order")]
        public virtual async Task<OrderDto> UpdateServiceContextAsync(Guid id, UpdateOrderServiceContextDto input)
        {
            var order = await GetForMutationAsync(id);
            await _orderManager.UpdateServiceContextAsync(order, (ServiceType)input.ServiceType, input.TableId);
            await _orderRepository.UpdateAsync(order, autoSave: true);

            return ObjectMapper.Map<OrderEntity, OrderDto>(order);
        }

        [Authorize(Policy = OrderPermissions.Orders.AddLine)]
        [OrderWriteGuarded]
        [SyncCommand("AddLine", "Order")]
        public virtual async Task<OrderDto> AddLineAsync(Guid id, AddOrderLineDto input)
        {
            var order = await GetForMutationAsync(id);

            // Kutuda yapılmış satışın şubedeki satış uygunluğu bulutta yeniden sorgulanmaz (bkz. OrderManager.AddLineAsync).
            if (ReplayContext.Operation == null)
            {
                await EnsureProductAvailableForSaleAsync(input.ProductVariantId, order.OrganizationUnitId);
            }

            var addedLine = await _orderManager.AddLineAsync(
                order, input.ProductVariantId, input.Quantity, input.SelectedModifierOptionIds);
            await _orderManager.RecalculateCampaignDiscountsAsync(order);
            await _orderRepository.UpdateAsync(order, autoSave: true);

            // Stok modülü bu olayla satırın reçete/modifier tüketimini aynı UoW içinde dondurur.
            await _localEventBus.PublishAsync(new OrderLineAddedEto
            {
                OrderId = order.Id,
                OrganizationUnitId = order.OrganizationUnitId,
                OrderLineId = addedLine.Id,
                ProductVariantId = addedLine.ProductVariantId,
                SelectedModifierOptionIds = addedLine.SelectedModifiers
                    .Select(x => x.ModifierOptionId).ToList()
            }, onUnitOfWorkComplete: false);

            return ObjectMapper.Map<OrderEntity, OrderDto>(order);
        }

        [Authorize(Policy = OrderPermissions.Orders.RemoveLine)]
        [OrderWriteGuarded]
        [SyncCommand("RemoveLine", "Order")]
        public virtual async Task<OrderDto> RemoveLineAsync(Guid id, int lineId)
        {
            var order = await GetForMutationAsync(id);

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
        [OrderWriteGuarded]
        [SyncCommand("CloseOrder", "Order")]
        public virtual async Task<OrderDto> CloseAsync(Guid id)
        {
            var order = await GetForMutationAsync(id);

            await _orderManager.CloseOrderAsync(order);
            await _orderRepository.UpdateAsync(order, autoSave: true);

            return ObjectMapper.Map<OrderEntity, OrderDto>(order);
        }

        [Authorize(Policy = OrderPermissions.Orders.Cancel)]
        [OrderWriteGuarded]
        [SyncCommand("CancelOrder", "Order")]
        public virtual async Task<OrderDto> CancelAsync(Guid id, CancelOrderDto input)
        {
            var order = await GetForMutationAsync(id);

            var linesBecomingWaste = await _orderManager.CancelOrderAsync(order, input.WasteReason, input.WasteReasonNote);
            await _orderRepository.UpdateAsync(order, autoSave: true);

            await _localEventBus.PublishAsync(
                new OrderCancelledEto
                {
                    OrderId = order.Id,
                    OrganizationUnitId = order.OrganizationUnitId,
                    OrderNumber = order.OrderNumber,
                    CancelledAt = Restaurant.Shared.Sync.ReplayContext.GetOperationTime(Clock)
                },
                onUnitOfWorkComplete: false);

            foreach (var line in linesBecomingWaste)
            {
                await PublishLineVoidedEventAsync(order, line);
            }

            return ObjectMapper.Map<OrderEntity, OrderDto>(order);
        }

        [Authorize(Policy = OrderPermissions.Orders.FireToKitchen)]
        [OrderWriteGuarded]
        [SyncCommand("FireLines", "Order")]
        public virtual async Task<OrderDto> FireLinesAsync(Guid id, OrderLineIdsDto input)
        {
            var order = await GetForMutationAsync(id);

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
        [OrderWriteGuarded]
        [SyncCommand("StartPreparingLines", "Order")]
        public virtual async Task<OrderDto> StartPreparingLinesAsync(Guid id, OrderLineIdsDto input)
        {
            var order = await GetForMutationAsync(id);

            _orderManager.StartPreparingLines(order, input.LineIds);
            await _orderRepository.UpdateAsync(order, autoSave: true);

            return ObjectMapper.Map<OrderEntity, OrderDto>(order);
        }

        [Authorize(Policy = OrderPermissions.Orders.MarkReady)]
        [OrderWriteGuarded]
        [SyncCommand("MarkLinesReady", "Order")]
        public virtual async Task<OrderDto> MarkLinesReadyAsync(Guid id, OrderLineIdsDto input)
        {
            var order = await GetForMutationAsync(id);

            _orderManager.MarkLinesReady(order, input.LineIds);
            await _orderRepository.UpdateAsync(order, autoSave: true);

            return ObjectMapper.Map<OrderEntity, OrderDto>(order);
        }

        [Authorize(Policy = OrderPermissions.Orders.MarkDelivered)]
        [OrderWriteGuarded]
        [SyncCommand("MarkLinesDelivered", "Order")]
        public virtual async Task<OrderDto> MarkLinesDeliveredAsync(Guid id, OrderLineIdsDto input)
        {
            var order = await GetForMutationAsync(id);

            _orderManager.MarkLinesDelivered(order, input.LineIds);
            await _orderRepository.UpdateAsync(order, autoSave: true);

            return ObjectMapper.Map<OrderEntity, OrderDto>(order);
        }

        [Authorize(Policy = OrderPermissions.Orders.DeliverDirectly)]
        [OrderWriteGuarded]
        [SyncCommand("DeliverLinesDirectly", "Order")]
        public virtual async Task<OrderDto> DeliverLinesDirectlyAsync(Guid id, OrderLineIdsDto input)
        {
            var order = await GetForMutationAsync(id);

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
        [OrderWriteGuarded]
        [SyncCommand("VoidLine", "Order")]
        public virtual async Task<OrderDto> VoidLineAsync(Guid id, int lineId)
        {
            var order = await GetForMutationAsync(id);

            _orderManager.VoidLine(order, lineId);
            await _orderManager.RecalculateCampaignDiscountsAsync(order);
            await _orderRepository.UpdateAsync(order, autoSave: true);

            return ObjectMapper.Map<OrderEntity, OrderDto>(order);
        }

        [Authorize(Policy = OrderPermissions.Orders.Comp)]
        [OrderWriteGuarded]
        [SyncCommand("CompLine", "Order")]
        public virtual async Task<OrderDto> CompLineAsync(Guid id, int lineId)
        {
            var order = await GetForMutationAsync(id);

            var line = _orderManager.CompLine(order, lineId);
            await _orderManager.RecalculateCampaignDiscountsAsync(order);
            await _orderRepository.UpdateAsync(order, autoSave: true);

            await PublishLineVoidedEventAsync(order, line);

            return ObjectMapper.Map<OrderEntity, OrderDto>(order);
        }

        [Authorize(Policy = OrderPermissions.Orders.Waste)]
        [OrderWriteGuarded]
        [SyncCommand("WasteLine", "Order")]
        public virtual async Task<OrderDto> WasteLineAsync(Guid id, int lineId, WasteOrderLineDto input)
        {
            var order = await GetForMutationAsync(id);

            var line = _orderManager.WasteLine(order, lineId, input.Reason, input.Note);
            await _orderManager.RecalculateCampaignDiscountsAsync(order);
            await _orderRepository.UpdateAsync(order, autoSave: true);

            await PublishLineVoidedEventAsync(order, line);

            return ObjectMapper.Map<OrderEntity, OrderDto>(order);
        }

        [Authorize(Policy = OrderPermissions.Orders.TakePayment)]
        [OrderWriteGuarded]
        [SyncCommand("AddPayment", "Order")]
        public virtual async Task<OrderDto> AddPaymentAsync(Guid id, AddPaymentDto input)
        {
            var order = await GetForMutationAsync(id);

            var cashierId = CurrentUser.GetId();
            var cashSessionId = await _cashSessionGuard.GetOpenSessionIdAsync(cashierId);

            if (input.PaymentType == PaymentType.Cash && cashSessionId == null)
            {
                await _cashSessionGuard.EnsureCashSessionOpenAsync(cashierId);
            }

            var replay = ReplayContext.Operation;
            Guid? paymentId = replay == null ? null : replay.SourceResult.GetProperty("payments").EnumerateArray()
                .Select(p => p.GetProperty("id").GetGuid()).Single(id => order.Payments.All(p => p.Id != id));
            order.AddPayment(input.PaymentType, input.Amount, input.Tip, ReplayContext.GetOperationTime(Clock), cashierId, cashSessionId, paymentId);
            await _orderRepository.UpdateAsync(order, autoSave: true);

            return ObjectMapper.Map<OrderEntity, OrderDto>(order);
        }

        [Authorize(Policy = OrderPermissions.Orders.ApplyDiscount)]
        [OrderWriteGuarded]
        [SyncCommand("ApplyDiscount", "Order")]
        public virtual async Task<OrderDto> ApplyDiscountAsync(Guid id, ApplyDiscountDto input)
        {
            var order = await GetForMutationAsync(id);

            order.ApplyDiscount(input.Amount);
            await _orderRepository.UpdateAsync(order, autoSave: true);

            return ObjectMapper.Map<OrderEntity, OrderDto>(order);
        }

        [Authorize(Policy = OrderPermissions.Orders.TransferOwnership)]
        [OrderWriteGuarded]
        public virtual async Task<OrderDto> TransferOwnershipAsync(Guid id, TransferOrderOwnershipDto input)
        {
            var order = await GetForMutationAsync(id);
            await _orderOwnershipManager.TransferAsync(
                order,
                input.TargetOrganizationUnitId,
                input.ExpectedOwnershipVersion,
                CurrentUser.Id,
                input.Reason,
                Activity.Current?.Id);

            await _orderRepository.UpdateAsync(order, autoSave: true);

            return ObjectMapper.Map<OrderEntity, OrderDto>(order);
        }

        [Authorize(Policy = OrderPermissions.Orders.View)]
        public virtual Task<int> GetOpenOrderCountAsync(Guid organizationUnitId) =>
            _openOrderCountProvider.GetOpenOrderCountAsync(organizationUnitId);

        private async Task<OrderEntity> GetForMutationAsync(Guid id)
        {
            var order = await _orderRepository.GetAsync(id);
            await _writeAuthorityGuard.EnsureCanWriteAsync(order);
            return order;
        }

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

            await EnsureProductIsActiveAsync(productVariantId);
        }

        /// <summary>
        /// Merkezde pasifleştirilen (ya da kaldırılan) ürün YENİ satışa eklenemez.
        ///
        /// Bu kontrol şube uygunluğundan ayrıdır: uygunluk "bu şube bu ürünü satıyor mu", aktiflik
        /// ise "bu ürün hâlâ satılıyor mu" sorusudur ve ikincisi merkezin kararıdır. Kutuya inen
        /// katalogda pasifleşme <c>IsActive=false</c>, kaldırılma ise soft delete olarak görünür;
        /// ikisi de yeni satırı engeller.
        ///
        /// AÇIK ADİSYONDAKİ SATIRLARA DOKUNULMAZ. Kontrol yalnızca satır eklerken çalışır; masada
        /// duran bir adisyonun ürünü merkezde pasifleştiği için satırın kaybolması, kasiyerin
        /// tahsil edemediği bir hesap demek olurdu.
        /// </summary>
        private async Task EnsureProductIsActiveAsync(Guid productVariantId)
        {
            var variant = await _productVariantRepository.FindAsync(productVariantId);

            if (variant is not { IsActive: true })
            {
                throw new BusinessException(OrderErrorCodes.ProductIsNotActive)
                    .WithData("ProductVariantId", productVariantId);
            }

            var product = await _productRepository.FindAsync(variant.ProductId);

            if (product is not { IsActive: true })
            {
                throw new BusinessException(OrderErrorCodes.ProductIsNotActive)
                    .WithData("ProductVariantId", productVariantId);
            }
        }

        /// <summary>
        /// Bir veya birden çok siparişin satırlarındaki benzersiz varyantları tek seferde çözer. KDS
        /// gibi ekranlar ürün adını ve stok modunu zaten sipariş cevabından alır; ayrıca geniş ürün
        /// lookup yüklemez.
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

            // Soft delete filtresi KAPALI okunur. Merkezde kaldırılan bir ürün
            // kutuya "silinmiş" olarak iner; filtre açık kalsaydı açık adisyondaki satırın adı ve
            // stok modu çözülemez, kasiyer masada duran hesabı okuyamazdı. Satırın kendisi zaten
            // korunuyor; onu OKUNAMAZ hâle getirmek de bozmakla aynı kapıya çıkar.
            Dictionary<Guid, ProductVariant> variants;
            Dictionary<Guid, Product> products;

            using (_dataFilter.Disable<ISoftDelete>())
            {
                variants = (await _productVariantRepository.GetListAsync(variant => variantIds.Contains(variant.Id)))
                    .ToDictionary(variant => variant.Id);

                var productIds = variants.Values.Select(variant => variant.ProductId).Distinct().ToList();

                products = (await _productRepository.GetListAsync(product => productIds.Contains(product.Id)))
                    .ToDictionary(product => product.Id);
            }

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
