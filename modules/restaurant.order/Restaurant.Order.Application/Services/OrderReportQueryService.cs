using Restaurant.Order.Dtos;
using Restaurant.Order.Entities;
using Restaurant.Order.Repositories;
using Restaurant.Products.Entities;
using Restaurant.Shared.Organizations;
using Volo.Abp.DependencyInjection;
using Volo.Abp.Domain.Repositories;

namespace Restaurant.Order.Services
{
    public class OrderReportQueryService : IOrderReportQueryService, ITransientDependency
    {
        private readonly IOrderRepository _orderRepository;
        private readonly IRepository<Product, Guid> _productRepository;
        private readonly IRepository<ProductVariant, Guid> _productVariantRepository;
        private readonly IReadOnlyRepository<Payment, Guid> _paymentRepository;
        private readonly BusinessDayManager _businessDayManager;

        public OrderReportQueryService(
            IOrderRepository orderRepository,
            IRepository<Product, Guid> productRepository,
            IRepository<ProductVariant, Guid> productVariantRepository,
            IReadOnlyRepository<Payment, Guid> paymentRepository,
            BusinessDayManager businessDayManager)
        {
            _orderRepository = orderRepository;
            _productRepository = productRepository;
            _productVariantRepository = productVariantRepository;
            _paymentRepository = paymentRepository;
            _businessDayManager = businessDayManager;
        }

        public async Task<BusinessDaySalesSummaryDto> GetBusinessDaySalesSummaryAsync(Guid organizationUnitId, DateTime fromDateTime, DateTime toDateTime)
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

        public async Task<BusinessDayLineSalesDto> GetBusinessDayLineSalesAsync(Guid organizationUnitId, DateTime fromDateTime, DateTime toDateTime)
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

        public async Task<HourlyDensityFactsDto> GetHourlyDensityFactsAsync(Guid organizationUnitId, DateTime fromDateTime, DateTime toDateTime)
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
                        ServiceType = (int)order.ServiceType,
                        ProductVariantId = line.ProductVariantId,
                        Quantity = line.Quantity,
                        NetRevenueExcludingVat = line.LineTotal - line.TaxAmount
                    });
                }
            }

            return new HourlyDensityFactsDto { Orders = orderFacts, Lines = lineFacts };
        }

        public async Task<KitchenPerformanceFactsDto> GetKitchenPerformanceFactsAsync(Guid organizationUnitId, DateTime fromDateTime, DateTime toDateTime)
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
        /// Sipariş satırının brüt miktarını hesaplar.
        /// </summary>
        private static decimal GrossLineAmount(OrderLine l) =>
            Math.Max(0, (l.Quantity * (l.UnitPrice + l.ModifierChargeAmount)) - l.DiscountAmount);

        /// <summary>
        /// İş gününü hesaplar.
        /// </summary>
        private static DateOnly ComputeBusinessDate(DateTime at, int dayStartHour)
        {
            return DateOnly.FromDateTime(at.TimeOfDay < TimeSpan.FromHours(dayStartHour) ? at.AddDays(-1) : at);
        }
    }
}
