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
using Restaurant.Shared.Settings;
using System;
using System.Globalization;
using System.Linq;
using System.Text;
using Volo.Abp;
using Volo.Abp.Application.Dtos;
using Volo.Abp.Data;
using Volo.Abp.Domain.Repositories;
using Volo.Abp.EventBus.Local;
using Volo.Abp.Settings;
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
        private readonly ITableRepository _tableRepository;
        private readonly BusinessDayManager _businessDayManager;
        private readonly IRepository<Campaign, Guid> _campaignRepository;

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
            ITableRepository tableRepository,
            BusinessDayManager businessDayManager,
            IRepository<Campaign, Guid> campaignRepository)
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
            _tableRepository = tableRepository;
            _businessDayManager = businessDayManager;
            _campaignRepository = campaignRepository;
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

        /// <summary>bkz. REST-221 kabul kriteri - iş günü bazlı adisyon listesi (denetim).</summary>
        [Authorize(Policy = OrderPermissions.Orders.ViewOrderReport)]
        public virtual async Task<PagedResultDto<OrderReportListItemDto>> GetOrderReportListAsync(GetOrderReportListInput input)
        {
            var organizationUnitId = input.OrganizationUnitId
                ?? OrganizationUnitContextGuard.GetRequiredCurrentOrganizationUnitId(_currentOu);

            var (fromDateTime, toDateTime) = await ComputeBusinessDayRangeAsync(
                organizationUnitId, input.FromBusinessDate, input.ToBusinessDate);

            var orders = await BuildFilteredOrderQueryAsync(
                organizationUnitId, fromDateTime, toDateTime,
                input.TableId, input.OpenedByUserId, input.ServiceType, input.SalesChannel);

            var totalCount = orders.Count;
            var page = orders
                .OrderByDescending(o => o.CreationTime)
                .Skip(input.SkipCount)
                .Take(input.MaxResultCount)
                .ToList();

            var items = await BuildReportListItemsAsync(page);
            return new PagedResultDto<OrderReportListItemDto>(totalCount, items);
        }

        /// <summary>bkz. REST-221 kabul kriteri "Adisyon detayı" - modifier/indirim/satır durumu mevcut OrderLineDto üzerinden, ayrıca masa numarası çözülür.</summary>
        [Authorize(Policy = OrderPermissions.Orders.ViewOrderReport)]
        public virtual async Task<OrderReportDetailDto> GetReportDetailAsync(Guid id)
        {
            var order = await _orderRepository.GetAsync(id);
            var dto = ObjectMapper.Map<OrderEntity, OrderReportDetailDto>(order);

            // bkz. REST-221/REST-217 - Payments artık owned DEĞİL (normal one-to-many), bu yüzden
            // AutoInclude YOKTUR ve order.Payments navigasyonu TAZE bir UOW'da (sipariş kapandıktan
            // SONRA ayrı bir istekte, tam olarak bu uç noktanın gerçek kullanım senaryosu)
            // boş dönebilir - GetBusinessDaySalesSummaryAsync/BuildReportListItemsAsync İLE AYNI
            // ayrı-sorgu deseni kullanılır, navigasyona GÜVENİLMEZ.
            var payments = await _paymentRepository.GetListAsync(p => p.OrderId == id);
            dto.Payments = ObjectMapper.Map<List<Payment>, List<PaymentDto>>(payments);

            await PopulateLineProductDetailsAsync(dto.Lines);
            dto.TableNumber = await ResolveTableNumberAsync(order.TableId);

            return dto;
        }

        /// <summary>bkz. REST-221 kabul kriteri "Açık adisyon listesi" - ANLIK görünüm; GetOrderReportListAsync'in AKSİNE iş günü aralığı yoktur, ambient OU filtresi devre dışı bırakılmaz (bkz. GetDiscountMarginReportAsync'teki in-memory filtreleme deseni - UI raporu, cross-module sistem çağrısı DEĞİL).</summary>
        [Authorize(Policy = OrderPermissions.Orders.ViewOrderReport)]
        public virtual async Task<List<OpenOrderDto>> GetOpenOrdersAsync(GetOpenOrdersInput input)
        {
            var organizationUnitId = input.OrganizationUnitId
                ?? OrganizationUnitContextGuard.GetRequiredCurrentOrganizationUnitId(_currentOu);

            var thresholdMinutes = await SettingProvider.GetAsync<int>(OrderSettings.LongOpenOrderThresholdMinutes);

            var queryable = await _orderRepository.GetQueryableAsync();
            queryable = queryable.Where(o => o.OrganizationUnitId == organizationUnitId && o.Status == OrderStatus.Open);

            if (input.TableId.HasValue)
            {
                queryable = queryable.Where(o => o.TableId == input.TableId.Value);
            }

            if (input.OpenedByUserId.HasValue)
            {
                queryable = queryable.Where(o => o.CreatorId == input.OpenedByUserId.Value);
            }

            if (input.ServiceType.HasValue)
            {
                queryable = queryable.Where(o => (int)o.ServiceType == input.ServiceType.Value);
            }

            if (input.SalesChannel.HasValue)
            {
                queryable = queryable.Where(o => (int)o.SalesChannel == input.SalesChannel.Value);
            }

            var openOrders = queryable.OrderBy(o => o.CreationTime).ToList();
            if (openOrders.Count == 0)
            {
                return new List<OpenOrderDto>();
            }

            var tableNumbers = await ResolveTableNumbersAsync(openOrders);
            var now = Clock.Now;

            return openOrders.Select(o =>
            {
                var elapsedMinutes = (int)(now - o.CreationTime).TotalMinutes;
                return new OpenOrderDto
                {
                    Id = o.Id,
                    OrderNumber = o.OrderNumber,
                    TableId = o.TableId,
                    TableNumber = o.TableId.HasValue ? tableNumbers.GetValueOrDefault(o.TableId.Value) : null,
                    ServiceType = (int)o.ServiceType,
                    SalesChannel = (int)o.SalesChannel,
                    OpenedAt = o.CreationTime,
                    OpenedByUserId = o.CreatorId,
                    ElapsedMinutes = elapsedMinutes,
                    IsLongOpen = elapsedMinutes >= thresholdMinutes,
                    CurrentAmount = o.TotalAmount
                };
            }).ToList();
        }

        /// <summary>bkz. REST-221 kabul kriteri "Yazdırma / dışa aktarım" - GetOrderReportListAsync İLE AYNI filtre, tam liste.</summary>
        [Authorize(Policy = OrderPermissions.Orders.ViewOrderReport)]
        public virtual async Task<byte[]> ExportOrderReportAsync(GetOrderReportListInput input)
        {
            var organizationUnitId = input.OrganizationUnitId
                ?? OrganizationUnitContextGuard.GetRequiredCurrentOrganizationUnitId(_currentOu);

            var (fromDateTime, toDateTime) = await ComputeBusinessDayRangeAsync(
                organizationUnitId, input.FromBusinessDate, input.ToBusinessDate);

            var orders = await BuildFilteredOrderQueryAsync(
                organizationUnitId, fromDateTime, toDateTime,
                input.TableId, input.OpenedByUserId, input.ServiceType, input.SalesChannel);

            var items = await BuildReportListItemsAsync(orders.OrderByDescending(o => o.CreationTime).ToList());
            return Encoding.UTF8.GetBytes(BuildCsv(items));
        }

        private async Task<(DateTime FromDateTime, DateTime ToDateTime)> ComputeBusinessDayRangeAsync(
            Guid organizationUnitId, DateOnly fromBusinessDate, DateOnly toBusinessDate)
        {
            var dayStartHour = await _businessDayManager.GetDayStartHourAsync(organizationUnitId);

            var fromDateTime = fromBusinessDate.ToDateTime(TimeOnly.MinValue).AddHours(dayStartHour);
            var toDateTime = toBusinessDate.AddDays(1).ToDateTime(TimeOnly.MinValue).AddHours(dayStartHour);

            return (fromDateTime, toDateTime);
        }

        /// <summary>
        /// bkz. REST-221 - IOrderRepository.GetListAsync'in fromDate/toDate parametreleri SAAT
        /// bileşenini YOK SAYIP (.Date) yalnızca takvim gününe göre filtreler (bkz.
        /// EfCoreOrderRepository.ApplyFilterAsync) - iş günü sınırı gece yarısından farklı bir saatte
        /// (ör. 06:00) başlayan şubelerde bu YANLIŞ siparişleri rapora dahil eder/dışlar.
        /// GetBusinessDaySalesSummaryAsync (REST-219) bu farkı TOPLAM tutarlar için tolere etmişti,
        /// ama bu rapor TEK TEK siparişleri listeleyip denetlediğinden (bkz. Jira "amacı denetim")
        /// yanlış siparişin yanlış güne düşmesi kabul edilemez - bu yüzden BİLEREK o metod değil,
        /// tam DateTime hassasiyetiyle doğrudan queryable kullanılır.
        /// </summary>
        private async Task<List<OrderEntity>> BuildFilteredOrderQueryAsync(
            Guid organizationUnitId, DateTime fromDateTime, DateTime toDateTime,
            Guid? tableId, Guid? openedByUserId, int? serviceType, int? salesChannel)
        {
            var queryable = await _orderRepository.GetQueryableAsync();

            queryable = queryable.Where(o =>
                o.OrganizationUnitId == organizationUnitId &&
                o.CreationTime >= fromDateTime &&
                o.CreationTime < toDateTime);

            if (tableId.HasValue)
            {
                queryable = queryable.Where(o => o.TableId == tableId.Value);
            }

            if (openedByUserId.HasValue)
            {
                queryable = queryable.Where(o => o.CreatorId == openedByUserId.Value);
            }

            if (serviceType.HasValue)
            {
                queryable = queryable.Where(o => (int)o.ServiceType == serviceType.Value);
            }

            if (salesChannel.HasValue)
            {
                queryable = queryable.Where(o => (int)o.SalesChannel == salesChannel.Value);
            }

            return queryable.ToList();
        }

        /// <summary>bkz. REST-219 GrossLineAmount İLE AYNI formül (İkram/Zayi/İptal satırları dahil, indirimsiz brüt).</summary>
        private static decimal GrossLineAmount(Entities.OrderLine l) =>
            Math.Max(0, (l.Quantity * (l.UnitPrice + l.ModifierChargeAmount)) - l.DiscountAmount);

        private async Task<List<OrderReportListItemDto>> BuildReportListItemsAsync(List<OrderEntity> orders)
        {
            if (orders.Count == 0)
            {
                return new List<OrderReportListItemDto>();
            }

            var orderIds = orders.Select(o => o.Id).ToHashSet();
            var payments = await _paymentRepository.GetListAsync(p => orderIds.Contains(p.OrderId));
            var paymentsByOrder = payments.ToLookup(p => p.OrderId);
            var tableNumbers = await ResolveTableNumbersAsync(orders);

            return orders.Select(o => new OrderReportListItemDto
            {
                Id = o.Id,
                OrderNumber = o.OrderNumber,
                TableId = o.TableId,
                TableNumber = o.TableId.HasValue ? tableNumbers.GetValueOrDefault(o.TableId.Value) : null,
                ServiceType = (int)o.ServiceType,
                SalesChannel = (int)o.SalesChannel,
                Status = (int)o.Status,
                OpenedAt = o.CreationTime,
                ClosedAt = o.ClosedAt,
                OpenedByUserId = o.CreatorId,
                LineCount = o.Lines.Count,
                GrossAmount = o.Lines.Sum(GrossLineAmount),
                DiscountAmount = o.Lines.Sum(l => l.DiscountAmount),
                NetAmount = o.TotalAmount,
                PaymentBreakdown = paymentsByOrder[o.Id]
                    .GroupBy(p => (int)p.Type)
                    .ToDictionary(g => g.Key, g => g.Sum(p => p.Amount))
            }).ToList();
        }

        /// <summary>bkz. REST-221 - Order modülü İÇİNDE (Table, cross-module DEĞİL, aynı modülün aggregate root'u), toplu çözüm.</summary>
        private async Task<Dictionary<Guid, string>> ResolveTableNumbersAsync(IReadOnlyCollection<OrderEntity> orders)
        {
            var tableIds = orders.Where(o => o.TableId.HasValue).Select(o => o.TableId!.Value).Distinct().ToList();
            if (tableIds.Count == 0)
            {
                return new Dictionary<Guid, string>();
            }

            var tables = await _tableRepository.GetListAsync(t => tableIds.Contains(t.Id));
            return tables.ToDictionary(t => t.Id, t => t.Number);
        }

        private async Task<string?> ResolveTableNumberAsync(Guid? tableId)
        {
            if (!tableId.HasValue)
            {
                return null;
            }

            var table = await _tableRepository.FindAsync(tableId.Value);
            return table?.Number;
        }

        private static string BuildCsv(List<OrderReportListItemDto> items)
        {
            var sb = new StringBuilder();
            sb.AppendLine("OrderId,OrderNumber,TableNumber,ServiceType,SalesChannel,Status,OpenedAt,ClosedAt,LineCount,GrossAmount,DiscountAmount,NetAmount");

            foreach (var item in items)
            {
                sb.AppendLine(string.Join(",",
                    item.Id,
                    CsvEscape(item.OrderNumber),
                    CsvEscape(item.TableNumber ?? string.Empty),
                    item.ServiceType,
                    item.SalesChannel,
                    item.Status,
                    item.OpenedAt.ToString("O", CultureInfo.InvariantCulture),
                    item.ClosedAt?.ToString("O", CultureInfo.InvariantCulture) ?? string.Empty,
                    item.LineCount,
                    item.GrossAmount.ToString(CultureInfo.InvariantCulture),
                    item.DiscountAmount.ToString(CultureInfo.InvariantCulture),
                    item.NetAmount.ToString(CultureInfo.InvariantCulture)));
            }

            return sb.ToString();
        }

        private static string CsvEscape(string value)
        {
            return value.Contains(',') || value.Contains('"') || value.Contains('\n')
                ? $"\"{value.Replace("\"", "\"\"")}\""
                : value;
        }

        /// <summary>bkz. REST-222 - satış raporunun ham veri kaynağı; GetBusinessDaySalesSummaryAsync İLE AYNI sipariş çekme/OU filtreleme deseni.</summary>
        public virtual async Task<BusinessDayLineSalesDto> GetBusinessDayLineSalesAsync(Guid organizationUnitId, DateTime fromDateTime, DateTime toDateTime)
        {
            var orders = await _orderRepository.GetListAsync(fromDate: fromDateTime, toDate: toDateTime, maxResultCount: int.MaxValue);
            orders = orders.Where(o => o.OrganizationUnitId == organizationUnitId && o.Status == OrderStatus.Closed).ToList();

            var lineFacts = new List<OrderLineSaleFactDto>();
            var modifierFacts = new List<ModifierSaleFactDto>();

            foreach (var order in orders)
            {
                foreach (var line in order.Lines)
                {
                    var category = line.Status switch
                    {
                        OrderLineStatus.Delivered => "Sold",
                        OrderLineStatus.Comp => "Comp",
                        OrderLineStatus.Waste => "Waste",
                        OrderLineStatus.Voided => "Voided",
                        _ => "Sold" // bkz. Order.IsFulfillmentComplete - kapalı bir siparişte bu durumlardan başkası OLAMAZ.
                    };

                    lineFacts.Add(new OrderLineSaleFactDto
                    {
                        ProductVariantId = line.ProductVariantId,
                        Quantity = line.Quantity,
                        GrossAmount = GrossLineAmount(line),
                        NetExcludingVatAmount = line.LineTotal - line.TaxAmount,
                        DiscountAmount = line.DiscountAmount,
                        ServiceType = (int)order.ServiceType,
                        SalesChannel = (int)order.SalesChannel,
                        Category = category
                    });

                    // bkz. BusinessDayLineSalesDto.ModifierSaleFactDto - yalnızca fiilen SATILAN
                    // (İkram/Zayi/İptal DIŞINDAKİ) satırlardaki seçimler "en çok tercih edilen"
                    // sayımına dahil edilir.
                    if (category == "Sold")
                    {
                        foreach (var selection in line.SelectedModifiers)
                        {
                            modifierFacts.Add(new ModifierSaleFactDto
                            {
                                ModifierOptionId = selection.ModifierOptionId,
                                ModifierGroupId = selection.ModifierGroupId,
                                Name = selection.Name,
                                Quantity = line.Quantity
                            });
                        }
                    }
                }
            }

            await PopulateVariantNamesAsync(lineFacts);

            return new BusinessDayLineSalesDto { Lines = lineFacts, ModifierSelections = modifierFacts };
        }

        /// <summary>bkz. REST-224 - saatlik satış yoğunluğu raporunun ham veri kaynağı.</summary>
        public virtual async Task<HourlyDensityFactsDto> GetHourlyDensityFactsAsync(Guid organizationUnitId, DateTime fromDateTime, DateTime toDateTime)
        {
            var dayStartHour = await _businessDayManager.GetDayStartHourAsync(organizationUnitId);

            var orders = await _orderRepository.GetListAsync(fromDate: fromDateTime, toDate: toDateTime, maxResultCount: int.MaxValue);
            orders = orders.Where(o => o.OrganizationUnitId == organizationUnitId && o.Status == OrderStatus.Closed).ToList();

            var orderFacts = new List<OrderDensityFactDto>();
            var lineFacts = new List<LineDensityFactDto>();

            foreach (var order in orders)
            {
                var businessDate = ComputeBusinessDate(order.CreationTime, dayStartHour);
                var dayOfWeek = (int)businessDate.DayOfWeek;
                var hour = order.CreationTime.Hour;

                var eligibleLines = order.Lines
                    .Where(l => l.Status is not (OrderLineStatus.Voided or OrderLineStatus.Comp or OrderLineStatus.Waste))
                    .ToList();

                orderFacts.Add(new OrderDensityFactDto
                {
                    OrderId = order.Id,
                    DayOfWeek = dayOfWeek,
                    Hour = hour,
                    ServiceType = (int)order.ServiceType,
                    SalesChannel = (int)order.SalesChannel,
                    NetRevenueExcludingVat = eligibleLines.Sum(l => l.LineTotal - l.TaxAmount)
                });

                foreach (var line in eligibleLines)
                {
                    lineFacts.Add(new LineDensityFactDto
                    {
                        DayOfWeek = dayOfWeek,
                        Hour = hour,
                        ProductVariantId = line.ProductVariantId,
                        NetRevenueExcludingVat = line.LineTotal - line.TaxAmount
                    });
                }
            }

            return new HourlyDensityFactsDto { Orders = orderFacts, Lines = lineFacts };
        }

        /// <summary>bkz. REST-229 - mutfak hazırlık süresi raporunun ham veri kaynağı; sipariş durumundan BAĞIMSIZ (bkz. arayüz üstü açıklaması).</summary>
        public virtual async Task<KitchenPerformanceFactsDto> GetKitchenPerformanceFactsAsync(Guid organizationUnitId, DateTime fromDateTime, DateTime toDateTime)
        {
            var queryable = await _orderRepository.GetQueryableAsync();
            queryable = queryable.Where(o =>
                o.OrganizationUnitId == organizationUnitId &&
                o.CreationTime >= fromDateTime &&
                o.CreationTime < toDateTime);
            var orders = queryable.ToList();

            var lineFacts = orders
                .SelectMany(o => o.Lines.Select(l => (Order: o, Line: l)))
                .Where(x => x.Line.Status == OrderLineStatus.Delivered &&
                    x.Line.FiredAt.HasValue && x.Line.ReadyAt.HasValue && x.Line.DeliveredAt.HasValue)
                .Select(x => new LinePrepFactDto
                {
                    OrderId = x.Order.Id,
                    ProductVariantId = x.Line.ProductVariantId,
                    Hour = x.Line.FiredAt!.Value.Hour,
                    PrepMinutes = (decimal)(x.Line.ReadyAt!.Value - x.Line.FiredAt!.Value).TotalMinutes,
                    ServiceDelayMinutes = (decimal)(x.Line.DeliveredAt!.Value - x.Line.ReadyAt!.Value).TotalMinutes,
                    TotalMinutes = (decimal)(x.Line.DeliveredAt!.Value - x.Line.FiredAt!.Value).TotalMinutes
                })
                .ToList();

            await PopulateKitchenFactVariantNamesAsync(lineFacts);

            return new KitchenPerformanceFactsDto { Lines = lineFacts };
        }

        private async Task PopulateKitchenFactVariantNamesAsync(List<LinePrepFactDto> lineFacts)
        {
            var variantIds = lineFacts.Select(f => f.ProductVariantId).Distinct().ToList();
            if (variantIds.Count == 0)
            {
                return;
            }

            var variants = (await _productVariantRepository.GetListAsync(v => variantIds.Contains(v.Id))).ToDictionary(v => v.Id);
            var productIds = variants.Values.Select(v => v.ProductId).Distinct().ToList();
            var products = (await _productRepository.GetListAsync(p => productIds.Contains(p.Id))).ToDictionary(p => p.Id);

            foreach (var fact in lineFacts)
            {
                if (!variants.TryGetValue(fact.ProductVariantId, out var variant) ||
                    !products.TryGetValue(variant.ProductId, out var product))
                {
                    continue;
                }

                fact.ProductVariantName = variant.Name is null ? product.Name : $"{product.Name} - {variant.Name}";
            }
        }

        private async Task PopulateVariantNamesAsync(List<OrderLineSaleFactDto> lineFacts)
        {
            var variantIds = lineFacts.Select(f => f.ProductVariantId).Distinct().ToList();
            if (variantIds.Count == 0)
            {
                return;
            }

            var variants = (await _productVariantRepository.GetListAsync(v => variantIds.Contains(v.Id)))
                .ToDictionary(v => v.Id);
            var productIds = variants.Values.Select(v => v.ProductId).Distinct().ToList();
            var products = (await _productRepository.GetListAsync(p => productIds.Contains(p.Id)))
                .ToDictionary(p => p.Id);

            foreach (var fact in lineFacts)
            {
                if (!variants.TryGetValue(fact.ProductVariantId, out var variant) ||
                    !products.TryGetValue(variant.ProductId, out var product))
                {
                    continue;
                }

                fact.ProductVariantName = variant.Name is null ? product.Name : $"{product.Name} - {variant.Name}";
            }
        }

        /// <summary>
        /// bkz. REST-228 - kampanya bazında kullanım/indirim/marj kırılımı. GetDiscountMarginReportAsync
        /// (REST-185) İLE FARKI: o TOPLAM bir sayı döner, bu KAMPANYA bazında kırar. YALNIZCA kapanmış
        /// siparişler (BuildFilteredOrderQueryAsync İLE AYNI iş günü hassasiyeti gerekçesi - REST-221),
        /// terminal-olmayan Voided/Comp/Waste satırları HARİÇ (GetDiscountMarginReportAsync'teki AYNI
        /// "satılmamış satırın marjı raporlanmaz" ilkesi).
        /// </summary>
        [Authorize(Policy = OrderPermissions.Orders.ViewCampaignUsageReport)]
        public virtual async Task<CampaignUsageReportDto> GetCampaignUsageReportAsync(GetCampaignUsageReportInput input)
        {
            var organizationUnitId = input.OrganizationUnitId
                ?? OrganizationUnitContextGuard.GetRequiredCurrentOrganizationUnitId(_currentOu);

            var dayStartHour = await _businessDayManager.GetDayStartHourAsync(organizationUnitId);
            var (fromDateTime, toDateTime) = await ComputeBusinessDayRangeAsync(organizationUnitId, input.FromBusinessDate, input.ToBusinessDate);

            var orders = await BuildCampaignReportOrdersQueryAsync(organizationUnitId, fromDateTime, toDateTime, input.SalesChannel);

            var facts = orders
                .SelectMany(o => o.Lines
                    .Where(l => l.Status is not (OrderLineStatus.Voided or OrderLineStatus.Comp or OrderLineStatus.Waste))
                    .Select(l => (Line: l, BusinessDate: ComputeBusinessDate(o.CreationTime, dayStartHour))))
                .ToList();

            var campaignFacts = facts.Where(f => f.Line.CampaignId.HasValue).ToList();
            var manualFacts = facts.Where(f => f.Line.CampaignId == null && f.Line.DiscountAmount > 0).ToList();
            var noDiscountFacts = facts.Where(f => f.Line.CampaignId == null && f.Line.DiscountAmount == 0).ToList();

            var campaignIds = campaignFacts.Select(f => f.Line.CampaignId!.Value).Distinct().ToList();
            var campaigns = (await _campaignRepository.GetListAsync(c => campaignIds.Contains(c.Id))).ToDictionary(c => c.Id);

            var campaignItems = campaignFacts
                .GroupBy(f => f.Line.CampaignId!.Value)
                .Select(g => BuildCampaignItem(g.Key, campaigns.GetValueOrDefault(g.Key), g.ToList()))
                .OrderByDescending(c => c.Financials.DiscountAmount)
                .ToList();

            await PopulateCampaignVariantNamesAsync(campaignItems);

            return new CampaignUsageReportDto
            {
                Campaigns = campaignItems,
                ManualDiscounts = BuildFinancials(manualFacts.Select(f => f.Line).ToList()),
                NoDiscount = BuildFinancials(noDiscountFacts.Select(f => f.Line).ToList())
            };
        }

        [Authorize(Policy = OrderPermissions.Orders.ViewCampaignUsageReport)]
        public virtual async Task<byte[]> ExportCampaignUsageReportAsync(GetCampaignUsageReportInput input)
        {
            var report = await GetCampaignUsageReportAsync(input);
            return Encoding.UTF8.GetBytes(BuildCampaignUsageCsv(report));
        }

        private async Task<List<OrderEntity>> BuildCampaignReportOrdersQueryAsync(
            Guid organizationUnitId, DateTime fromDateTime, DateTime toDateTime, int? salesChannel)
        {
            var queryable = await _orderRepository.GetQueryableAsync();

            queryable = queryable.Where(o =>
                o.OrganizationUnitId == organizationUnitId &&
                o.Status == OrderStatus.Closed &&
                o.CreationTime >= fromDateTime &&
                o.CreationTime < toDateTime);

            if (salesChannel.HasValue)
            {
                queryable = queryable.Where(o => (int)o.SalesChannel == salesChannel.Value);
            }

            return queryable.ToList();
        }

        /// <summary>bkz. BusinessDayManager.ComputeBusinessDateAsync İLE AYNI formül - dayStartHour zaten TEK seferde çözüldüğünden burada senkron/saf olarak tekrarlanır (siparişler için ayrı ayrı async çağrı yapmamak için).</summary>
        private static DateOnly ComputeBusinessDate(DateTime at, int dayStartHour)
        {
            return DateOnly.FromDateTime(at.TimeOfDay < TimeSpan.FromHours(dayStartHour) ? at.AddDays(-1) : at);
        }

        private static CampaignUsageItemDto BuildCampaignItem(
            Guid campaignId, Campaign? campaign, List<(Entities.OrderLine Line, DateOnly BusinessDate)> facts)
        {
            var lines = facts.Select(f => f.Line).ToList();

            var topVariants = lines
                .GroupBy(l => l.ProductVariantId)
                .Select(g => new CampaignVariantUsageDto
                {
                    ProductVariantId = g.Key,
                    Quantity = g.Sum(l => l.Quantity),
                    NetRevenueExcludingVat = g.Sum(l => l.LineTotal - l.TaxAmount)
                })
                .OrderByDescending(v => v.NetRevenueExcludingVat)
                .Take(10)
                .ToList();

            var dailyTrend = facts
                .GroupBy(f => f.BusinessDate)
                .Select(g => new CampaignDailyUsageDto
                {
                    BusinessDate = g.Key,
                    UsageCount = g.Count(),
                    DiscountAmount = g.Sum(f => f.Line.DiscountAmount)
                })
                .OrderBy(d => d.BusinessDate)
                .ToList();

            return new CampaignUsageItemDto
            {
                CampaignId = campaignId,
                CampaignName = campaign?.Name ?? string.Empty,
                ValidFrom = campaign?.ValidFrom,
                ValidTo = campaign?.ValidTo,
                Financials = BuildFinancials(lines),
                TopVariants = topVariants,
                DailyTrend = dailyTrend
            };
        }

        /// <summary>bkz. REST-181 kuralı - marj KDV HARİÇ net ciro üzerinden.</summary>
        private static CampaignFinancialsDto BuildFinancials(List<Entities.OrderLine> lines)
        {
            var netRevenueExcludingVat = lines.Sum(l => l.LineTotal - l.TaxAmount);
            var cost = lines.Where(l => l.UnitCost.HasValue).Sum(l => l.Quantity * l.UnitCost!.Value);
            var marginPercent = netRevenueExcludingVat == 0
                ? 0
                : Math.Round((netRevenueExcludingVat - cost) / netRevenueExcludingVat * 100, 2, MidpointRounding.AwayFromZero);

            return new CampaignFinancialsDto
            {
                LineCount = lines.Count,
                DiscountAmount = lines.Sum(l => l.DiscountAmount),
                NetRevenueExcludingVat = netRevenueExcludingVat,
                Cost = cost,
                MarginPercent = marginPercent
            };
        }

        private async Task PopulateCampaignVariantNamesAsync(List<CampaignUsageItemDto> campaignItems)
        {
            var variantIds = campaignItems.SelectMany(c => c.TopVariants).Select(v => v.ProductVariantId).Distinct().ToList();
            if (variantIds.Count == 0)
            {
                return;
            }

            var variants = (await _productVariantRepository.GetListAsync(v => variantIds.Contains(v.Id))).ToDictionary(v => v.Id);
            var productIds = variants.Values.Select(v => v.ProductId).Distinct().ToList();
            var products = (await _productRepository.GetListAsync(p => productIds.Contains(p.Id))).ToDictionary(p => p.Id);

            foreach (var variantUsage in campaignItems.SelectMany(c => c.TopVariants))
            {
                if (!variants.TryGetValue(variantUsage.ProductVariantId, out var variant) ||
                    !products.TryGetValue(variant.ProductId, out var product))
                {
                    continue;
                }

                variantUsage.ProductVariantName = variant.Name is null ? product.Name : $"{product.Name} - {variant.Name}";
            }
        }

        private static string BuildCampaignUsageCsv(CampaignUsageReportDto report)
        {
            var sb = new StringBuilder();
            var ci = CultureInfo.InvariantCulture;

            sb.AppendLine("== KAMPANYALAR ==");
            sb.AppendLine("CampaignId,CampaignName,LineCount,DiscountAmount,NetRevenueExcludingVat,Cost,MarginPercent");
            foreach (var item in report.Campaigns)
            {
                sb.AppendLine(string.Join(",",
                    item.CampaignId, CsvEscape(item.CampaignName), item.Financials.LineCount,
                    item.Financials.DiscountAmount.ToString(ci), item.Financials.NetRevenueExcludingVat.ToString(ci),
                    item.Financials.Cost.ToString(ci), item.Financials.MarginPercent.ToString(ci)));
            }

            sb.AppendLine();
            sb.AppendLine("== KARSILASTIRMA (MANUEL INDIRIM vs INDIRIMSIZ) ==");
            sb.AppendLine("Group,LineCount,DiscountAmount,NetRevenueExcludingVat,Cost,MarginPercent");
            AppendFinancialsRow(sb, "ManualDiscounts", report.ManualDiscounts, ci);
            AppendFinancialsRow(sb, "NoDiscount", report.NoDiscount, ci);

            return sb.ToString();
        }

        private static void AppendFinancialsRow(StringBuilder sb, string label, CampaignFinancialsDto financials, CultureInfo ci)
        {
            sb.AppendLine(string.Join(",",
                label, financials.LineCount, financials.DiscountAmount.ToString(ci),
                financials.NetRevenueExcludingVat.ToString(ci), financials.Cost.ToString(ci), financials.MarginPercent.ToString(ci)));
        }

        /// <summary>
        /// bkz. REST-225 - İptal(Voided)/İkram(Comp)/Zayi(Waste) satırlarının yönetsel denetimi.
        /// GetDiscountMarginReportAsync/GetCampaignUsageReportAsync'in AKSİNE BİLEREK SADECE kapalı
        /// siparişlerle SINIRLANMAZ - bir satır sipariş HENÜZ AÇIKKEN de İptal/İkram/Zayi edilebilir
        /// ve bu davranış denetiminin konusu "satış" değil "eylemin kendisi"dir.
        /// </summary>
        [Authorize(Policy = OrderPermissions.Orders.ViewVoidCompWasteReport)]
        public virtual async Task<VoidCompWasteReportDto> GetVoidCompWasteReportAsync(GetVoidCompWasteReportInput input)
        {
            var organizationUnitId = input.OrganizationUnitId
                ?? OrganizationUnitContextGuard.GetRequiredCurrentOrganizationUnitId(_currentOu);

            var (fromDateTime, toDateTime) = await ComputeBusinessDayRangeAsync(organizationUnitId, input.FromBusinessDate, input.ToBusinessDate);
            var orders = await BuildVoidCompWasteOrdersQueryAsync(organizationUnitId, fromDateTime, toDateTime, input.StaffUserId);

            var (topCompVariants, topWasteVariants) = BuildTopVariants(orders);
            await PopulateIncidentVariantNamesAsync(topCompVariants, topWasteVariants);

            return new VoidCompWasteReportDto
            {
                ByType = BuildTypeSummary(orders),
                ByWasteReason = BuildWasteReasonSummary(orders),
                ByStaff = BuildStaffBehavior(orders),
                TopCompVariants = topCompVariants,
                TopWasteVariants = topWasteVariants
            };
        }

        [Authorize(Policy = OrderPermissions.Orders.ViewVoidCompWasteReport)]
        public virtual async Task<byte[]> ExportVoidCompWasteReportAsync(GetVoidCompWasteReportInput input)
        {
            var report = await GetVoidCompWasteReportAsync(input);
            return Encoding.UTF8.GetBytes(BuildVoidCompWasteCsv(report));
        }

        private async Task<List<OrderEntity>> BuildVoidCompWasteOrdersQueryAsync(
            Guid organizationUnitId, DateTime fromDateTime, DateTime toDateTime, Guid? staffUserId)
        {
            var queryable = await _orderRepository.GetQueryableAsync();

            queryable = queryable.Where(o =>
                o.OrganizationUnitId == organizationUnitId &&
                o.CreationTime >= fromDateTime &&
                o.CreationTime < toDateTime);

            if (staffUserId.HasValue)
            {
                queryable = queryable.Where(o => o.CreatorId == staffUserId.Value);
            }

            return queryable.ToList();
        }

        private static List<TypeSummaryItemDto> BuildTypeSummary(List<OrderEntity> orders)
        {
            var allLines = orders.SelectMany(o => o.Lines).ToList();

            return new List<TypeSummaryItemDto>
            {
                BuildTypeSummaryItem("Voided", allLines.Where(l => l.Status == OrderLineStatus.Voided)),
                BuildTypeSummaryItem("Comp", allLines.Where(l => l.Status == OrderLineStatus.Comp)),
                BuildTypeSummaryItem("Waste", allLines.Where(l => l.Status == OrderLineStatus.Waste))
            };
        }

        private static TypeSummaryItemDto BuildTypeSummaryItem(string type, IEnumerable<Entities.OrderLine> lines)
        {
            var list = lines.ToList();
            return new TypeSummaryItemDto { Type = type, LineCount = list.Count, Amount = list.Sum(GrossLineAmount) };
        }

        private static List<WasteReasonSummaryItemDto> BuildWasteReasonSummary(List<OrderEntity> orders)
        {
            return orders
                .SelectMany(o => o.Lines)
                .Where(l => l.Status == OrderLineStatus.Waste)
                .GroupBy(l => l.WasteReason!.Value)
                .Select(g => new WasteReasonSummaryItemDto
                {
                    WasteReason = (int)g.Key,
                    LineCount = g.Count(),
                    Amount = g.Sum(GrossLineAmount)
                })
                .OrderByDescending(w => w.LineCount)
                .ToList();
        }

        /// <summary>bkz. Jira kuralı - kişi bazında MUTLAK sayı değil, kişinin KENDİ adisyon hacmine göre ORAN.</summary>
        private static List<StaffBehaviorItemDto> BuildStaffBehavior(List<OrderEntity> orders)
        {
            var byStaff = orders
                .Where(o => o.CreatorId.HasValue)
                .GroupBy(o => o.CreatorId!.Value)
                .Select(g =>
                {
                    var staffOrders = g.ToList();
                    var totalOrderCount = staffOrders.Count;
                    var voidedOrderCount = staffOrders.Count(o => o.Lines.Any(l => l.Status == OrderLineStatus.Voided));
                    var compOrderCount = staffOrders.Count(o => o.Lines.Any(l => l.Status == OrderLineStatus.Comp));
                    var wasteOrderCount = staffOrders.Count(o => o.Lines.Any(l => l.Status == OrderLineStatus.Waste));

                    return new StaffBehaviorItemDto
                    {
                        StaffUserId = g.Key,
                        TotalOrderCount = totalOrderCount,
                        VoidedOrderCount = voidedOrderCount,
                        CompOrderCount = compOrderCount,
                        WasteOrderCount = wasteOrderCount,
                        VoidedRatio = Ratio(voidedOrderCount, totalOrderCount),
                        CompRatio = Ratio(compOrderCount, totalOrderCount),
                        WasteRatio = Ratio(wasteOrderCount, totalOrderCount)
                    };
                })
                .ToList();

            ApplyOutlierFlags(byStaff, s => s.VoidedRatio, (s, v) => s.IsVoidedOutlier = v);
            ApplyOutlierFlags(byStaff, s => s.CompRatio, (s, v) => s.IsCompOutlier = v);
            ApplyOutlierFlags(byStaff, s => s.WasteRatio, (s, v) => s.IsWasteOutlier = v);

            return byStaff.OrderByDescending(s => s.CompRatio).ToList();
        }

        private static decimal Ratio(int count, int total)
        {
            return total == 0 ? 0 : Math.Round((decimal)count / total * 100, 2, MidpointRounding.AwayFromZero);
        }

        /// <summary>
        /// bkz. Jira kuralı "sıra dışı davranış vurgusu" - ortalama + 1 standart sapmanın ÜZERİNDEKİ
        /// personel işaretlenir (basit, denetlenebilir bir istatistiksel eşik - sabit bir yüzde
        /// yerine RAPORDAKİ diğer personelin dağılımına göre bağıl). 2'den az personel varsa
        /// (tek kişilik veri) anlamlı bir "ortalama"dan söz edilemez, kimse işaretlenmez.
        /// </summary>
        private static void ApplyOutlierFlags(
            List<StaffBehaviorItemDto> staff, Func<StaffBehaviorItemDto, decimal> selector, Action<StaffBehaviorItemDto, bool> setFlag)
        {
            if (staff.Count < 2)
            {
                return;
            }

            var values = staff.Select(selector).ToList();
            var average = values.Average();
            var variance = values.Sum(v => (v - average) * (v - average)) / values.Count;
            var stdDev = (decimal)Math.Sqrt((double)variance);
            var threshold = average + stdDev;

            foreach (var s in staff)
            {
                setFlag(s, selector(s) > threshold);
            }
        }

        private static (List<VariantIncidentItemDto> Comp, List<VariantIncidentItemDto> Waste) BuildTopVariants(List<OrderEntity> orders)
        {
            var allLines = orders.SelectMany(o => o.Lines).ToList();

            return (
                BuildVariantIncidents(allLines.Where(l => l.Status == OrderLineStatus.Comp)),
                BuildVariantIncidents(allLines.Where(l => l.Status == OrderLineStatus.Waste)));
        }

        private static List<VariantIncidentItemDto> BuildVariantIncidents(IEnumerable<Entities.OrderLine> lines)
        {
            return lines
                .GroupBy(l => l.ProductVariantId)
                .Select(g => new VariantIncidentItemDto
                {
                    ProductVariantId = g.Key,
                    LineCount = g.Count(),
                    Amount = g.Sum(GrossLineAmount)
                })
                .OrderByDescending(v => v.LineCount)
                .Take(10)
                .ToList();
        }

        private async Task PopulateIncidentVariantNamesAsync(List<VariantIncidentItemDto> compVariants, List<VariantIncidentItemDto> wasteVariants)
        {
            var allIncidents = compVariants.Concat(wasteVariants).ToList();
            var variantIds = allIncidents.Select(v => v.ProductVariantId).Distinct().ToList();
            if (variantIds.Count == 0)
            {
                return;
            }

            var variants = (await _productVariantRepository.GetListAsync(v => variantIds.Contains(v.Id))).ToDictionary(v => v.Id);
            var productIds = variants.Values.Select(v => v.ProductId).Distinct().ToList();
            var products = (await _productRepository.GetListAsync(p => productIds.Contains(p.Id))).ToDictionary(p => p.Id);

            foreach (var incident in allIncidents)
            {
                if (!variants.TryGetValue(incident.ProductVariantId, out var variant) ||
                    !products.TryGetValue(variant.ProductId, out var product))
                {
                    continue;
                }

                incident.ProductVariantName = variant.Name is null ? product.Name : $"{product.Name} - {variant.Name}";
            }
        }

        private static string BuildVoidCompWasteCsv(VoidCompWasteReportDto report)
        {
            var sb = new StringBuilder();
            var ci = CultureInfo.InvariantCulture;

            sb.AppendLine("== TUR BAZINDA ==");
            sb.AppendLine("Type,LineCount,Amount");
            foreach (var item in report.ByType)
            {
                sb.AppendLine(string.Join(",", item.Type, item.LineCount, item.Amount.ToString(ci)));
            }

            sb.AppendLine();
            sb.AppendLine("== ZAYI SEBEBI ==");
            sb.AppendLine("WasteReason,LineCount,Amount");
            foreach (var item in report.ByWasteReason)
            {
                sb.AppendLine(string.Join(",", item.WasteReason, item.LineCount, item.Amount.ToString(ci)));
            }

            sb.AppendLine();
            sb.AppendLine("== PERSONEL (ORAN) ==");
            sb.AppendLine("StaffUserId,TotalOrderCount,VoidedRatio,CompRatio,WasteRatio,IsVoidedOutlier,IsCompOutlier,IsWasteOutlier");
            foreach (var item in report.ByStaff)
            {
                sb.AppendLine(string.Join(",",
                    item.StaffUserId, item.TotalOrderCount, item.VoidedRatio.ToString(ci), item.CompRatio.ToString(ci),
                    item.WasteRatio.ToString(ci), item.IsVoidedOutlier, item.IsCompOutlier, item.IsWasteOutlier));
            }

            sb.AppendLine();
            sb.AppendLine("== EN COK IKRAM EDILEN URUNLER ==");
            sb.AppendLine("ProductVariantId,ProductVariantName,LineCount,Amount");
            foreach (var item in report.TopCompVariants)
            {
                sb.AppendLine(string.Join(",", item.ProductVariantId, CsvEscape(item.ProductVariantName ?? string.Empty), item.LineCount, item.Amount.ToString(ci)));
            }

            sb.AppendLine();
            sb.AppendLine("== EN COK ZAYI OLAN URUNLER ==");
            sb.AppendLine("ProductVariantId,ProductVariantName,LineCount,Amount");
            foreach (var item in report.TopWasteVariants)
            {
                sb.AppendLine(string.Join(",", item.ProductVariantId, CsvEscape(item.ProductVariantName ?? string.Empty), item.LineCount, item.Amount.ToString(ci)));
            }

            return sb.ToString();
        }

        /// <summary>
        /// bkz. REST-226 - masa devir hızı/doluluk raporu. Yalnızca DineIn (bkz. Jira kuralı - paket/
        /// gel-al masa kullanmaz). Oturum süresi Order.CreationTime -&gt; Order.ClosedAt (REST-221)
        /// arasındaki GERÇEK fark - iş günü sınırına göre KIRPILMAZ (23:30-00:40 = 70 dk, bkz. sınıf
        /// üstü açıklaması TableTurnoverReportDto).
        /// </summary>
        [Authorize(Policy = OrderPermissions.Orders.ViewTableTurnoverReport)]
        public virtual async Task<TableTurnoverReportDto> GetTableTurnoverReportAsync(GetTableTurnoverReportInput input)
        {
            var organizationUnitId = input.OrganizationUnitId
                ?? OrganizationUnitContextGuard.GetRequiredCurrentOrganizationUnitId(_currentOu);

            var (fromDateTime, toDateTime) = await ComputeBusinessDayRangeAsync(organizationUnitId, input.FromBusinessDate, input.ToBusinessDate);
            var rangeMinutes = (decimal)(toDateTime - fromDateTime).TotalMinutes;
            var longSessionThresholdMinutes = await SettingProvider.GetAsync<int>(OrderSettings.LongDineInSessionThresholdMinutes);

            var tables = await _tableRepository.GetListAsync(t => t.OrganizationUnitId == organizationUnitId);
            var orders = await BuildDineInOrdersQueryAsync(organizationUnitId, fromDateTime, toDateTime);

            var hourlyMinutes = new Dictionary<int, decimal>();
            var tableFacts = tables
                .Select(t => BuildTableFact(t, orders.Where(o => o.TableId == t.Id).ToList(), longSessionThresholdMinutes, hourlyMinutes))
                .ToList();

            return new TableTurnoverReportDto
            {
                ByTable = tableFacts.Select(f => BuildTableItem(f, rangeMinutes)).OrderByDescending(x => x.OrderCount).ToList(),
                ByZone = BuildZoneBreakdown(tableFacts, rangeMinutes),
                ByHour = BuildHourlyBreakdown(hourlyMinutes, tables.Count),
                StillOpenSessionCount = tableFacts.Sum(f => f.StillOpenCount)
            };
        }

        [Authorize(Policy = OrderPermissions.Orders.ViewTableTurnoverReport)]
        public virtual async Task<byte[]> ExportTableTurnoverReportAsync(GetTableTurnoverReportInput input)
        {
            var report = await GetTableTurnoverReportAsync(input);
            return Encoding.UTF8.GetBytes(BuildTableTurnoverCsv(report));
        }

        private async Task<List<OrderEntity>> BuildDineInOrdersQueryAsync(Guid organizationUnitId, DateTime fromDateTime, DateTime toDateTime)
        {
            var queryable = await _orderRepository.GetQueryableAsync();

            queryable = queryable.Where(o =>
                o.OrganizationUnitId == organizationUnitId &&
                o.ServiceType == ServiceType.DineIn &&
                o.TableId != null &&
                o.CreationTime >= fromDateTime &&
                o.CreationTime < toDateTime);

            return queryable.ToList();
        }

        /// <summary>bkz. REST-226 - bir masanın rapor aralığındaki HAM gerçekleri (henüz DTO'ya dönüştürülmemiş) - ByTable VE ByZone'un AYNI, DOĞRU ağırlıklandırılmış veriden türetilebilmesi için.</summary>
        private sealed class TableFact
        {
            public Guid TableId;
            public string TableNumber = string.Empty;
            public string? Zone;
            public int OrderCount;
            public int StillOpenCount;
            public decimal Revenue;
            public List<decimal> NormalSessionMinutes = new();
            public List<decimal> OutlierSessionMinutes = new();
        }

        private static TableFact BuildTableFact(
            Entities.Table table, List<OrderEntity> tableOrders, int longSessionThresholdMinutes, Dictionary<int, decimal> hourlyMinutes)
        {
            var fact = new TableFact
            {
                TableId = table.Id,
                TableNumber = table.Number,
                Zone = table.Zone,
                OrderCount = tableOrders.Count,
                StillOpenCount = tableOrders.Count(o => o.Status == OrderStatus.Open),
                Revenue = tableOrders.Where(o => o.Status == OrderStatus.Closed).Sum(o => o.TotalAmount)
            };

            foreach (var order in tableOrders.Where(o => o.ClosedAt.HasValue))
            {
                var minutes = (decimal)(order.ClosedAt!.Value - order.CreationTime).TotalMinutes;

                if (minutes > longSessionThresholdMinutes)
                {
                    fact.OutlierSessionMinutes.Add(minutes);
                }
                else
                {
                    fact.NormalSessionMinutes.Add(minutes);
                }

                // bkz. Jira kuralı - "aşırı uzun" yalnızca ORTALAMA süreden ayrıştırılır; masa o süre
                // boyunca FİİLEN dolu olduğundan doluluk oranına (saatlik dahil) HER İKİSİ de dahildir.
                AccumulateHourlyOccupancy(hourlyMinutes, order.CreationTime, order.ClosedAt!.Value);
            }

            return fact;
        }

        private static TableTurnoverItemDto BuildTableItem(TableFact fact, decimal rangeMinutes)
        {
            var occupiedMinutes = fact.NormalSessionMinutes.Sum() + fact.OutlierSessionMinutes.Sum();

            return new TableTurnoverItemDto
            {
                TableId = fact.TableId,
                TableNumber = fact.TableNumber,
                Zone = fact.Zone,
                OrderCount = fact.OrderCount,
                NormalSessionCount = fact.NormalSessionMinutes.Count,
                OutlierSessionCount = fact.OutlierSessionMinutes.Count,
                StillOpenSessionCount = fact.StillOpenCount,
                AverageSessionMinutes = RoundMinutes(AverageOrZero(fact.NormalSessionMinutes)),
                Revenue = fact.Revenue,
                OccupancyRatePercent = RoundPercent(rangeMinutes == 0 ? 0 : occupiedMinutes / rangeMinutes * 100)
            };
        }

        private static List<ZoneTurnoverItemDto> BuildZoneBreakdown(List<TableFact> tableFacts, decimal rangeMinutes)
        {
            return tableFacts
                .GroupBy(f => f.Zone)
                .Select(g =>
                {
                    var allNormalMinutes = g.SelectMany(f => f.NormalSessionMinutes).ToList();
                    var occupiedMinutes = g.Sum(f => f.NormalSessionMinutes.Sum() + f.OutlierSessionMinutes.Sum());
                    var zoneRangeMinutes = rangeMinutes * g.Count(); // her masa KENDİ aralığı kadar katkı verir.

                    return new ZoneTurnoverItemDto
                    {
                        Zone = g.Key,
                        TableCount = g.Count(),
                        OrderCount = g.Sum(f => f.OrderCount),
                        AverageSessionMinutes = RoundMinutes(AverageOrZero(allNormalMinutes)),
                        Revenue = g.Sum(f => f.Revenue),
                        OccupancyRatePercent = RoundPercent(zoneRangeMinutes == 0 ? 0 : occupiedMinutes / zoneRangeMinutes * 100)
                    };
                })
                .OrderByDescending(z => z.OccupancyRatePercent)
                .ToList();
        }

        private static List<HourlyOccupancyItemDto> BuildHourlyBreakdown(Dictionary<int, decimal> hourlyMinutes, int tableCount)
        {
            var possibleMinutesPerHour = tableCount * 60m;

            return Enumerable.Range(0, 24)
                .Select(hour =>
                {
                    var occupiedMinutes = hourlyMinutes.GetValueOrDefault(hour);
                    return new HourlyOccupancyItemDto
                    {
                        Hour = hour,
                        OccupiedMinutes = RoundMinutes(occupiedMinutes),
                        OccupancyRatePercent = RoundPercent(possibleMinutesPerHour == 0 ? 0 : occupiedMinutes / possibleMinutesPerHour * 100)
                    };
                })
                .ToList();
        }

        /// <summary>bkz. REST-226 - bir oturumun [start,end) aralığını takvim SAATİ dilimlerine böler (ör. 19:45-21:15 -&gt; 19:15dk, 20:60dk, 21:15dk); gece yarısını/çoklu günü doğal olarak destekler.</summary>
        private static void AccumulateHourlyOccupancy(Dictionary<int, decimal> hourlyMinutes, DateTime start, DateTime end)
        {
            var cursor = start;
            while (cursor < end)
            {
                var nextHourBoundary = new DateTime(cursor.Year, cursor.Month, cursor.Day, cursor.Hour, 0, 0, cursor.Kind).AddHours(1);
                var segmentEnd = nextHourBoundary < end ? nextHourBoundary : end;

                hourlyMinutes[cursor.Hour] = hourlyMinutes.GetValueOrDefault(cursor.Hour) + (decimal)(segmentEnd - cursor).TotalMinutes;
                cursor = segmentEnd;
            }
        }

        private static decimal AverageOrZero(List<decimal> values) => values.Count == 0 ? 0 : values.Average();

        private static decimal RoundMinutes(decimal value) => Math.Round(value, 2, MidpointRounding.AwayFromZero);

        private static decimal RoundPercent(decimal value) => Math.Round(value, 2, MidpointRounding.AwayFromZero);

        private static string BuildTableTurnoverCsv(TableTurnoverReportDto report)
        {
            var sb = new StringBuilder();
            var ci = CultureInfo.InvariantCulture;

            sb.AppendLine("== MASA ==");
            sb.AppendLine("TableId,TableNumber,Zone,OrderCount,NormalSessionCount,OutlierSessionCount,StillOpenSessionCount,AverageSessionMinutes,Revenue,OccupancyRatePercent");
            foreach (var item in report.ByTable)
            {
                sb.AppendLine(string.Join(",",
                    item.TableId, CsvEscape(item.TableNumber), CsvEscape(item.Zone ?? "Atanmamış"),
                    item.OrderCount, item.NormalSessionCount, item.OutlierSessionCount, item.StillOpenSessionCount,
                    item.AverageSessionMinutes.ToString(ci), item.Revenue.ToString(ci), item.OccupancyRatePercent.ToString(ci)));
            }

            sb.AppendLine();
            sb.AppendLine("== BOLGE ==");
            sb.AppendLine("Zone,TableCount,OrderCount,AverageSessionMinutes,Revenue,OccupancyRatePercent");
            foreach (var item in report.ByZone)
            {
                sb.AppendLine(string.Join(",",
                    CsvEscape(item.Zone ?? "Atanmamış"), item.TableCount, item.OrderCount,
                    item.AverageSessionMinutes.ToString(ci), item.Revenue.ToString(ci), item.OccupancyRatePercent.ToString(ci)));
            }

            sb.AppendLine();
            sb.AppendLine("== SAAT DILIMI ==");
            sb.AppendLine("Hour,OccupiedMinutes,OccupancyRatePercent");
            foreach (var item in report.ByHour)
            {
                sb.AppendLine(string.Join(",", item.Hour, item.OccupiedMinutes.ToString(ci), item.OccupancyRatePercent.ToString(ci)));
            }

            return sb.ToString();
        }

        /// <summary>
        /// bkz. REST-227 - bahşişin doğru ölçümü/raporlanması (Payment.Tip sınıf üstü yorumunun vaat
        /// ettiği Faz 5 raporu). Dağıtım (havuz) hesabı BİLİNÇLİ olarak KAPSAM DIŞI - yalnızca ölçüm.
        /// "Kişi" Payment.ReceivedByUserId'dir (tahsil eden) - REST-223'ün Order.CreatorId için
        /// işaret ettiği belirsizliğe BURADA KONU DEĞİL (bkz. TipReportDto sınıf üstü açıklaması).
        /// </summary>
        [Authorize(Policy = OrderPermissions.Orders.ViewTipReport)]
        public virtual async Task<TipReportDto> GetTipReportAsync(GetTipReportInput input)
        {
            var organizationUnitId = input.OrganizationUnitId
                ?? OrganizationUnitContextGuard.GetRequiredCurrentOrganizationUnitId(_currentOu);

            var (fromDateTime, toDateTime) = await ComputeBusinessDayRangeAsync(organizationUnitId, input.FromBusinessDate, input.ToBusinessDate);

            var queryable = await _orderRepository.GetQueryableAsync();
            queryable = queryable.Where(o =>
                o.OrganizationUnitId == organizationUnitId &&
                o.Status == OrderStatus.Closed &&
                o.CreationTime >= fromDateTime &&
                o.CreationTime < toDateTime);
            var orders = queryable.ToList();

            var orderIds = orders.Select(o => o.Id).ToHashSet();
            var payments = (await _paymentRepository.GetListAsync(p => orderIds.Contains(p.OrderId)))
                .Where(p => p.Tip > 0)
                .ToList();

            var totalTipAmount = payments.Sum(p => p.Tip);
            var totalRevenue = orders.Sum(o => o.TotalAmount);
            var cashTipCountsTowardCashRegister = await SettingProvider.GetAsync<bool>(SharedSettings.TipsCountTowardCash);

            return new TipReportDto
            {
                TotalTipAmount = totalTipAmount,
                TotalRevenue = totalRevenue,
                TipToRevenueRatioPercent = totalRevenue == 0 ? 0 : Math.Round(totalTipAmount / totalRevenue * 100, 2, MidpointRounding.AwayFromZero),
                ByPaymentType = payments
                    .GroupBy(p => p.Type)
                    .Select(g => new PaymentTypeTipItemDto { PaymentType = (int)g.Key, TipAmount = g.Sum(p => p.Tip), PaymentCount = g.Count() })
                    .OrderByDescending(x => x.TipAmount)
                    .ToList(),
                ByStaff = payments
                    .GroupBy(p => p.ReceivedByUserId)
                    .Select(g => new StaffTipItemDto { StaffUserId = g.Key, TipAmount = g.Sum(p => p.Tip), PaymentCount = g.Count() })
                    .OrderByDescending(x => x.TipAmount)
                    .ToList(),
                ByHour = payments
                    .GroupBy(p => p.PaidAt.Hour)
                    .Select(g => new HourlyTipItemDto { Hour = g.Key, TipAmount = g.Sum(p => p.Tip) })
                    .OrderBy(x => x.Hour)
                    .ToList(),
                CashTipAmount = payments.Where(p => p.Type == PaymentType.Cash).Sum(p => p.Tip),
                CashTipCountsTowardCashRegister = cashTipCountsTowardCashRegister
            };
        }

        [Authorize(Policy = OrderPermissions.Orders.ViewTipReport)]
        public virtual async Task<byte[]> ExportTipReportAsync(GetTipReportInput input)
        {
            var report = await GetTipReportAsync(input);
            return Encoding.UTF8.GetBytes(BuildTipReportCsv(report));
        }

        private static string BuildTipReportCsv(TipReportDto report)
        {
            var sb = new StringBuilder();
            var ci = CultureInfo.InvariantCulture;

            sb.AppendLine("== OZET ==");
            sb.AppendLine("TotalTipAmount,TotalRevenue,TipToRevenueRatioPercent,CashTipAmount,CashTipCountsTowardCashRegister");
            sb.AppendLine(string.Join(",",
                report.TotalTipAmount.ToString(ci), report.TotalRevenue.ToString(ci), report.TipToRevenueRatioPercent.ToString(ci),
                report.CashTipAmount.ToString(ci), report.CashTipCountsTowardCashRegister));

            sb.AppendLine();
            sb.AppendLine("== ODEME TIPI ==");
            sb.AppendLine("PaymentType,TipAmount,PaymentCount");
            foreach (var item in report.ByPaymentType)
            {
                sb.AppendLine(string.Join(",", item.PaymentType, item.TipAmount.ToString(ci), item.PaymentCount));
            }

            sb.AppendLine();
            sb.AppendLine("== PERSONEL ==");
            sb.AppendLine("StaffUserId,TipAmount,PaymentCount");
            foreach (var item in report.ByStaff)
            {
                sb.AppendLine(string.Join(",", item.StaffUserId?.ToString() ?? "Bilinmiyor", item.TipAmount.ToString(ci), item.PaymentCount));
            }

            sb.AppendLine();
            sb.AppendLine("== SAAT DILIMI ==");
            sb.AppendLine("Hour,TipAmount");
            foreach (var item in report.ByHour)
            {
                sb.AppendLine(string.Join(",", item.Hour, item.TipAmount.ToString(ci)));
            }

            return sb.ToString();
        }

        /// <summary>
        /// bkz. REST-223 - garson performans raporu. "Garson" HER YERDE (bahşiş HARİÇ)
        /// Order.CreatorId'dir - bkz. StaffPerformanceReportDto.StaffIdentityNote (bilinçli
        /// yaklaşıklık, netleştirme kararı bu ticket'ın kendisinde işaretlendi). Yalnızca kapanmış
        /// siparişler (GetCampaignUsageReportAsync/GetTipReportAsync İLE AYNI gerekçe - "performans"
        /// REALİZE edilmiş ciroyu ölçer).
        /// </summary>
        [Authorize(Policy = OrderPermissions.Orders.ViewStaffPerformanceReport)]
        public virtual async Task<StaffPerformanceReportDto> GetStaffPerformanceReportAsync(GetStaffPerformanceReportInput input)
        {
            var organizationUnitId = input.OrganizationUnitId
                ?? OrganizationUnitContextGuard.GetRequiredCurrentOrganizationUnitId(_currentOu);

            var (fromDateTime, toDateTime) = await ComputeBusinessDayRangeAsync(organizationUnitId, input.FromBusinessDate, input.ToBusinessDate);

            var queryable = await _orderRepository.GetQueryableAsync();
            queryable = queryable.Where(o =>
                o.OrganizationUnitId == organizationUnitId &&
                o.Status == OrderStatus.Closed &&
                o.CreationTime >= fromDateTime &&
                o.CreationTime < toDateTime);
            var orders = queryable.ToList();

            var orderIds = orders.Select(o => o.Id).ToHashSet();
            var payments = await _paymentRepository.GetListAsync(p => orderIds.Contains(p.OrderId));

            // bkz. GetStaffPerformanceReportInput.CashSessionId - bu sistemde ayrı bir Vardiya
            // kavramı YOK, CashSession en yakın karşılık; verilirse yalnızca o oturumda ödemesi olan
            // adisyonlar rapora dahil edilir (TÜM metrikler bu daraltılmış kümeden hesaplanır).
            if (input.CashSessionId.HasValue)
            {
                var sessionOrderIds = payments
                    .Where(p => p.CashSessionId == input.CashSessionId.Value)
                    .Select(p => p.OrderId)
                    .ToHashSet();

                orders = orders.Where(o => sessionOrderIds.Contains(o.Id)).ToList();
                orderIds = orders.Select(o => o.Id).ToHashSet();
                payments = payments.Where(p => orderIds.Contains(p.OrderId)).ToList();
            }

            // bkz. StaffPerformanceItemDto - bir kişi YALNIZCA adisyon açmış (CreatorId) OLABİLİR,
            // YALNIZCA ödeme/bahşiş tahsil etmiş (ReceivedByUserId) OLABİLİR, ya da ikisi de OLABİLİR;
            // BİRLEŞİM alınır ki hiçbiri sessizce rapordan düşmesin.
            var staffIds = orders
                .Where(o => o.CreatorId.HasValue).Select(o => o.CreatorId!.Value)
                .Union(payments.Where(p => p.ReceivedByUserId.HasValue).Select(p => p.ReceivedByUserId!.Value))
                .Distinct()
                .ToList();

            var items = staffIds
                .Select(staffId => BuildStaffPerformanceItem(staffId, orders, payments))
                .OrderByDescending(i => i.TotalRevenue)
                .ToList();

            return new StaffPerformanceReportDto
            {
                ByStaff = items,
                ByHour = orders
                    .GroupBy(o => o.CreationTime.Hour)
                    .Select(g => new HourlyOrderCountDto { Hour = g.Key, OrderCount = g.Count() })
                    .OrderBy(h => h.Hour)
                    .ToList()
            };
        }

        [Authorize(Policy = OrderPermissions.Orders.ViewStaffPerformanceReport)]
        public virtual async Task<byte[]> ExportStaffPerformanceReportAsync(GetStaffPerformanceReportInput input)
        {
            var report = await GetStaffPerformanceReportAsync(input);
            return Encoding.UTF8.GetBytes(BuildStaffPerformanceCsv(report));
        }

        private static StaffPerformanceItemDto BuildStaffPerformanceItem(Guid staffId, List<OrderEntity> orders, List<Payment> payments)
        {
            var staffOrders = orders.Where(o => o.CreatorId == staffId).ToList();
            var orderCount = staffOrders.Count;
            var allLines = staffOrders.SelectMany(o => o.Lines).ToList();

            var totalRevenue = allLines.Sum(l => l.LineTotal - l.TaxAmount);
            var totalModifiers = allLines.Sum(l => l.SelectedModifiers.Count);

            var compOrderCount = staffOrders.Count(o => o.Lines.Any(l => l.Status == OrderLineStatus.Comp));
            var voidedOrderCount = staffOrders.Count(o => o.Lines.Any(l => l.Status == OrderLineStatus.Voided));
            var discountedOrderCount = staffOrders.Count(o => o.Lines.Any(l => l.DiscountAmount > 0));

            // bkz. StaffPerformanceItemDto.TipAmount - Order.CreatorId DEĞİL, Payment.ReceivedByUserId
            // (REST-227 İLE AYNI kimlik) - bilerek FARKLI bir popülasyon (bkz. sınıf üstü açıklaması).
            var staffPayments = payments.Where(p => p.ReceivedByUserId == staffId).ToList();
            var tipAmount = staffPayments.Sum(p => p.Tip);
            var collectedPaymentAmount = staffPayments.Sum(p => p.Amount);

            return new StaffPerformanceItemDto
            {
                StaffUserId = staffId,
                OrderCount = orderCount,
                TotalRevenue = totalRevenue,
                AverageOrderAmount = orderCount == 0 ? 0 : Math.Round(totalRevenue / orderCount, 2, MidpointRounding.AwayFromZero),
                AverageModifiersPerOrder = orderCount == 0 ? 0 : Math.Round((decimal)totalModifiers / orderCount, 2, MidpointRounding.AwayFromZero),
                CompRatio = Ratio(compOrderCount, orderCount),
                VoidedRatio = Ratio(voidedOrderCount, orderCount),
                DiscountRatio = Ratio(discountedOrderCount, orderCount),
                TipAmount = tipAmount,
                CollectedPaymentAmount = collectedPaymentAmount,
                TipToCollectedPaymentRatioPercent = collectedPaymentAmount == 0
                    ? null
                    : Math.Round(tipAmount / collectedPaymentAmount * 100, 2, MidpointRounding.AwayFromZero)
            };
        }

        private static string BuildStaffPerformanceCsv(StaffPerformanceReportDto report)
        {
            var sb = new StringBuilder();
            var ci = CultureInfo.InvariantCulture;

            sb.AppendLine("== NOT ==");
            sb.AppendLine(CsvEscape(report.StaffIdentityNote));

            sb.AppendLine();
            sb.AppendLine("== PERSONEL ==");
            sb.AppendLine("StaffUserId,OrderCount,TotalRevenue,AverageOrderAmount,AverageModifiersPerOrder,CompRatio,VoidedRatio,DiscountRatio,TipAmount,CollectedPaymentAmount,TipToCollectedPaymentRatioPercent");
            foreach (var item in report.ByStaff)
            {
                sb.AppendLine(string.Join(",",
                    item.StaffUserId, item.OrderCount, item.TotalRevenue.ToString(ci), item.AverageOrderAmount.ToString(ci),
                    item.AverageModifiersPerOrder.ToString(ci), item.CompRatio.ToString(ci), item.VoidedRatio.ToString(ci),
                    item.DiscountRatio.ToString(ci), item.TipAmount.ToString(ci), item.CollectedPaymentAmount.ToString(ci),
                    item.TipToCollectedPaymentRatioPercent?.ToString(ci) ?? string.Empty));
            }

            sb.AppendLine();
            sb.AppendLine("== SAAT DILIMI ==");
            sb.AppendLine("Hour,OrderCount");
            foreach (var item in report.ByHour)
            {
                sb.AppendLine(string.Join(",", item.Hour, item.OrderCount));
            }

            return sb.ToString();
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
        /// lookup yüklemez. bkz. REST-221 - GetListAsync (çoklu sipariş) VE GetReportDetailAsync (tek
        /// sipariş) ORTAK kullanır, bu yüzden IReadOnlyCollection&lt;OrderDto&gt; DEĞİL doğrudan satır
        /// listesi alır.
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
