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
            IReadOnlyRepository<Payment, Guid> paymentRepository)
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
            await PopulateLineProductDetailsAsync(dtos);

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
        /// bkz. REST-185 - eligibleLines (terminal olmayan) satırların brüt/net tutarlarından
        /// marj hesaplar; TotalDiscountAmount TÜM satırlar (terminal DAHİL) üzerinden - bkz.
        /// OrderLine.DiscountAmount "ne kadar indirim verdik" felsefesi (REST-204).
        /// </summary>
        [Authorize(Policy = OrderPermissions.Orders.ViewDiscountMarginReport)]
        public virtual async Task<DiscountMarginReportDto> GetDiscountMarginReportAsync(DateTime fromDate, DateTime toDate, Guid? organizationUnitId = null)
        {
            var orders = await _orderRepository.GetListAsync(fromDate: fromDate, toDate: toDate, maxResultCount: int.MaxValue);

            if (organizationUnitId.HasValue)
            {
                orders = orders.Where(o => o.OrganizationUnitId == organizationUnitId.Value).ToList();
            }

            var allLines = orders.SelectMany(o => o.Lines).ToList();
            var eligibleLines = allLines
                .Where(l => l.Status is not (OrderLineStatus.Voided or OrderLineStatus.Comp or OrderLineStatus.Waste))
                .ToList();

            var grossRevenue = eligibleLines.Sum(l => l.Quantity * (l.UnitPrice + l.ModifierChargeAmount));
            var grossRevenueTax = eligibleLines.Sum(l =>
                Math.Round(l.Quantity * (l.UnitPrice + l.ModifierChargeAmount) * l.TaxRate / (100 + l.TaxRate), 2, MidpointRounding.AwayFromZero));
            var totalDiscountAmount = allLines.Sum(l => l.DiscountAmount);
            var netRevenueAfterDiscount = allLines.Sum(l => l.LineTotal);
            var totalCost = eligibleLines.Where(l => l.UnitCost.HasValue).Sum(l => l.Quantity * l.UnitCost!.Value);
            var netRevenueExcludingTax = allLines.Sum(l => l.LineTotal - l.TaxAmount);

            var grossRevenueExcludingTax = grossRevenue - grossRevenueTax;
            var marginBeforeDiscount = grossRevenueExcludingTax - totalCost;
            var marginAfterDiscount = netRevenueExcludingTax - totalCost;

            return new DiscountMarginReportDto
            {
                GrossRevenue = grossRevenue,
                TotalDiscountAmount = totalDiscountAmount,
                NetRevenueAfterDiscount = netRevenueAfterDiscount,
                TotalCost = totalCost,
                NetRevenueExcludingTax = netRevenueExcludingTax,
                MarginBeforeDiscount = marginBeforeDiscount,
                MarginAfterDiscount = marginAfterDiscount,
                MarginPercentBeforeDiscount = grossRevenueExcludingTax == 0
                    ? 0
                    : Math.Round(marginBeforeDiscount / grossRevenueExcludingTax * 100, 2, MidpointRounding.AwayFromZero),
                MarginPercentAfterDiscount = netRevenueExcludingTax == 0
                    ? 0
                    : Math.Round(marginAfterDiscount / netRevenueExcludingTax * 100, 2, MidpointRounding.AwayFromZero),
                OrderCount = orders.Count,
                LineCount = eligibleLines.Count
            };
        }

        /// <summary>
        /// bkz. REST-208 - EnsureProductAvailableForSaleAsync ile aynı desen: OU açıkça parametre
        /// olarak geldiğinden ambient IMultiOrganizationUnit filtresi devre dışı bırakılıp tüm açık
        /// siparişler çekilip bellekte OU'ya göre sayılır (bkz. GetDiscountMarginReportAsync'teki
        /// aynı in-memory filtreleme emsali - IOrderRepository.GetCountAsync'e OU parametresi yok).
        /// </summary>
        public virtual async Task<int> GetOpenOrderCountAsync(Guid organizationUnitId)
        {
            using (_dataFilter.Disable<IMultiOrganizationUnit>())
            {
                var openOrders = await _orderRepository.GetListAsync(
                    status: (int)OrderStatus.Open, maxResultCount: int.MaxValue);

                return openOrders.Count(o => o.OrganizationUnitId == organizationUnitId);
            }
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

        /// <summary>bkz. REST-219 - GetDiscountMarginReportAsync İLE AYNI in-memory OU filtreleme deseni (IOrderRepository.GetListAsync'e OU parametresi yok).</summary>
        public virtual async Task<BusinessDaySalesSummaryDto> GetBusinessDaySalesSummaryAsync(Guid organizationUnitId, DateTime fromDateTime, DateTime toDateTime)
        {
            var orders = await _orderRepository.GetListAsync(fromDate: fromDateTime, toDate: toDateTime, maxResultCount: int.MaxValue);
            orders = orders.Where(o => o.OrganizationUnitId == organizationUnitId).ToList();

            var closedOrders = orders.Where(o => o.Status == OrderStatus.Closed).ToList();
            var cancelledOrderCount = orders.Count(o => o.Status == OrderStatus.Cancelled);

            var allLines = closedOrders.SelectMany(o => o.Lines).ToList();
            var eligibleLines = allLines
                .Where(l => l.Status is not (OrderLineStatus.Voided or OrderLineStatus.Comp or OrderLineStatus.Waste))
                .ToList();
            var compLines = allLines.Where(l => l.Status == OrderLineStatus.Comp).ToList();
            var wasteLines = allLines.Where(l => l.Status == OrderLineStatus.Waste).ToList();

            // bkz. REST-219 - Comp/Waste satırlarının LineTotal'ı Order.RecalculateLineTotal
            // tarafından 0'a çekilir (ciro 0 sayılır); "ne kadar ikram/zayi edildi" için satırın
            // İNDİRİMSİZ brüt tutarı (SetDiscount'taki AYNI formül) ayrıca hesaplanır.
            static decimal GrossLineAmount(Entities.OrderLine l) =>
                Math.Max(0, (l.Quantity * (l.UnitPrice + l.ModifierChargeAmount)) - l.DiscountAmount);

            var grossRevenue = eligibleLines.Sum(l => l.Quantity * (l.UnitPrice + l.ModifierChargeAmount));
            var grossRevenueTax = eligibleLines.Sum(l =>
                Math.Round(l.Quantity * (l.UnitPrice + l.ModifierChargeAmount) * l.TaxRate / (100 + l.TaxRate), 2, MidpointRounding.AwayFromZero));
            var totalDiscountAmount = allLines.Sum(l => l.DiscountAmount);
            var netRevenueAfterDiscount = allLines.Sum(l => l.LineTotal);
            var netRevenueExcludingTax = allLines.Sum(l => l.LineTotal - l.TaxAmount);

            var closedOrderIds = closedOrders.Select(o => o.Id).ToHashSet();
            var payments = await _paymentRepository.GetListAsync(p => closedOrderIds.Contains(p.OrderId));

            return new BusinessDaySalesSummaryDto
            {
                GrossRevenue = grossRevenue,
                VatAmount = grossRevenueTax,
                DiscountAmount = totalDiscountAmount,
                CompAmount = compLines.Sum(GrossLineAmount),
                CompLineCount = compLines.Count,
                WasteAmount = wasteLines.Sum(GrossLineAmount),
                WasteLineCount = wasteLines.Count,
                NetRevenueAfterDiscount = netRevenueAfterDiscount,
                NetRevenueExcludingVat = netRevenueExcludingTax,
                OrderCount = closedOrders.Count,
                CancelledOrderCount = cancelledOrderCount,
                CashAmount = payments.Where(p => p.Type == PaymentType.Cash).Sum(p => p.Amount),
                CardAmount = payments.Where(p => p.Type == PaymentType.Card).Sum(p => p.Amount),
                MealCardAmount = payments.Where(p => p.Type == PaymentType.MealCard).Sum(p => p.Amount),
                OtherAmount = payments.Where(p => p.Type == PaymentType.Other).Sum(p => p.Amount),
                RevenueByServiceType = closedOrders
                    .GroupBy(o => (int)o.ServiceType)
                    .ToDictionary(g => g.Key, g => g.Sum(o => o.TotalAmount)),
                RevenueBySalesChannel = closedOrders
                    .GroupBy(o => (int)o.SalesChannel)
                    .ToDictionary(g => g.Key, g => g.Sum(o => o.TotalAmount)),
                VariantSales = eligibleLines
                    .GroupBy(l => l.ProductVariantId)
                    .Select(g => new VariantSalesDto { ProductVariantId = g.Key, Amount = g.Sum(l => l.LineTotal) })
                    .ToList()
            };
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
        /// Sipariş listesindeki benzersiz varyantları tek seferde çözer. KDS gibi ekranlar ürün
        /// adını ve stok modunu zaten sipariş cevabından alır; ayrıca geniş ürün lookup yüklemez.
        /// </summary>
        private async Task PopulateLineProductDetailsAsync(IReadOnlyCollection<OrderDto> orders)
        {
            var variantIds = orders
                .SelectMany(order => order.Lines)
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

            foreach (var line in orders.SelectMany(order => order.Lines))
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
