using Microsoft.AspNetCore.Authorization;
using Restaurant.Order.Dtos;
using Restaurant.Order.Entities;
using Restaurant.Order.Repositories;
using Restaurant.Products.Entities;
using Restaurant.Shared.Data;
using Restaurant.Shared.Organizations;
using Restaurant.Shared.Settings;
using System.Globalization;
using System.Text;
using Volo.Abp.Application.Dtos;
using Volo.Abp.Domain.Repositories;
using Volo.Abp.Settings;
using OrderEntity = Restaurant.Order.Entities.Order;

namespace Restaurant.Order.Services
{
    public class OrderReportAppService : AppService, IOrderReportAppService
    {
        private readonly IOrderRepository _orderRepository;
        private readonly IRepository<Product, Guid> _productRepository;
        private readonly IRepository<ProductVariant, Guid> _productVariantRepository;
        private readonly ICurrentOrganizationUnit _currentOu;
        private readonly IReadOnlyRepository<Payment, Guid> _paymentRepository;
        private readonly ITableRepository _tableRepository;
        private readonly BusinessDayManager _businessDayManager;
        private readonly IRepository<Campaign, Guid> _campaignRepository;
        private readonly IOrderReportQueryService _orderReportQueryService;

        public OrderReportAppService(
            IOrderRepository orderRepository,
            IRepository<Product, Guid> productRepository,
            IRepository<ProductVariant, Guid> productVariantRepository,
            ICurrentOrganizationUnit currentOu,
            IReadOnlyRepository<Payment, Guid> paymentRepository,
            ITableRepository tableRepository,
            BusinessDayManager businessDayManager,
            IRepository<Campaign, Guid> campaignRepository,
            IOrderReportQueryService orderReportQueryService)
        {
            _orderRepository = orderRepository;
            _productRepository = productRepository;
            _productVariantRepository = productVariantRepository;
            _currentOu = currentOu;
            _paymentRepository = paymentRepository;
            _tableRepository = tableRepository;
            _businessDayManager = businessDayManager;
            _campaignRepository = campaignRepository;
            _orderReportQueryService = orderReportQueryService;
        }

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

        [Authorize(Policy = OrderPermissions.Orders.ViewOrderReport)]
        public virtual Task<BusinessDaySalesSummaryDto> GetBusinessDaySalesSummaryAsync(Guid organizationUnitId, DateTime fromDateTime, DateTime toDateTime)
            => _orderReportQueryService.GetBusinessDaySalesSummaryAsync(organizationUnitId, fromDateTime, toDateTime);

        [Authorize(Policy = OrderPermissions.Orders.ViewOrderReport)]
        public virtual Task<BusinessDayLineSalesDto> GetBusinessDayLineSalesAsync(Guid organizationUnitId, DateTime fromDateTime, DateTime toDateTime)
            => _orderReportQueryService.GetBusinessDayLineSalesAsync(organizationUnitId, fromDateTime, toDateTime);

        [Authorize(Policy = OrderPermissions.Orders.ViewOrderReport)]
        public virtual Task<HourlyDensityFactsDto> GetHourlyDensityFactsAsync(Guid organizationUnitId, DateTime fromDateTime, DateTime toDateTime)
            => _orderReportQueryService.GetHourlyDensityFactsAsync(organizationUnitId, fromDateTime, toDateTime);

        [Authorize(Policy = OrderPermissions.Orders.ViewOrderReport)]
        public virtual Task<KitchenPerformanceFactsDto> GetKitchenPerformanceFactsAsync(Guid organizationUnitId, DateTime fromDateTime, DateTime toDateTime)
            => _orderReportQueryService.GetKitchenPerformanceFactsAsync(organizationUnitId, fromDateTime, toDateTime);

        [Authorize(Policy = OrderPermissions.Orders.ViewOrderReport)]
        public virtual async Task<PagedResultDto<OrderReportListItemDto>> GetOrderReportListAsync(GetOrderReportListInput input)
        {
            var organizationUnitId = input.OrganizationUnitId
                ?? OrganizationUnitContextGuard.GetRequiredCurrentOrganizationUnitId(_currentOu);

            var (fromDateTime, toDateTime) = await ComputeBusinessDayRangeAsync(
                organizationUnitId, input.FromBusinessDate, input.ToBusinessDate);
            var dayStartHour = await _businessDayManager.GetDayStartHourAsync(organizationUnitId);

            var orders = await BuildFilteredOrderQueryAsync(
                organizationUnitId, fromDateTime, toDateTime,
                input.TableId, input.OpenedByUserId, input.ServiceType, input.SalesChannel, input.Status, input.Hour, input.BusinessDayOfWeek, dayStartHour);

            var totalCount = orders.Count;
            var page = orders
                .OrderByDescending(o => o.CreationTime)
                .Skip(input.SkipCount)
                .Take(input.MaxResultCount)
                .ToList();

            var items = await BuildReportListItemsAsync(page);
            return new PagedResultDto<OrderReportListItemDto>(totalCount, items);
        }

        [Authorize(Policy = OrderPermissions.Orders.ViewOrderReport)]
        public virtual async Task<OrderReportDetailDto> GetReportDetailAsync(Guid id)
        {
            var order = await _orderRepository.GetAsync(id);
            var dto = ObjectMapper.Map<OrderEntity, OrderReportDetailDto>(order);

            var payments = await _paymentRepository.GetListAsync(p => p.OrderId == id);
            dto.Payments = ObjectMapper.Map<List<Payment>, List<PaymentDto>>(payments);

            await PopulateLineProductDetailsAsync(dto.Lines);
            dto.TableNumber = await ResolveTableNumberAsync(order.TableId);

            return dto;
        }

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

        [Authorize(Policy = OrderPermissions.Orders.ViewOrderReport)]
        public virtual async Task<byte[]> ExportOrderReportAsync(GetOrderReportListInput input)
        {
            var organizationUnitId = input.OrganizationUnitId
                ?? OrganizationUnitContextGuard.GetRequiredCurrentOrganizationUnitId(_currentOu);

            var (fromDateTime, toDateTime) = await ComputeBusinessDayRangeAsync(
                organizationUnitId, input.FromBusinessDate, input.ToBusinessDate);
            var dayStartHour = await _businessDayManager.GetDayStartHourAsync(organizationUnitId);

            var orders = await BuildFilteredOrderQueryAsync(
                organizationUnitId, fromDateTime, toDateTime,
                input.TableId, input.OpenedByUserId, input.ServiceType, input.SalesChannel, input.Status, input.Hour, input.BusinessDayOfWeek, dayStartHour);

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

        private async Task<List<OrderEntity>> BuildFilteredOrderQueryAsync(
            Guid organizationUnitId, DateTime fromDateTime, DateTime toDateTime,
            Guid? tableId, Guid? openedByUserId, int? serviceType, int? salesChannel, int? status, int? hour, int? businessDayOfWeek, int dayStartHour)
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

            if (status.HasValue)
            {
                queryable = queryable.Where(o => (int)o.Status == status.Value);
            }

            var orders = queryable.ToList();
            if (hour.HasValue) orders = orders.Where(o => o.CreationTime.Hour == hour.Value).ToList();
            if (businessDayOfWeek.HasValue) orders = orders.Where(o => (int)ComputeBusinessDate(o.CreationTime, dayStartHour).DayOfWeek == businessDayOfWeek.Value).ToList();
            return orders;
        }

        /// <summary>
        /// Sipariş satırının brüt miktarını hesaplar.
        /// </summary>
        private static decimal GrossLineAmount(OrderLine l) =>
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

        /// <summary>
        /// Verilen siparişler için tablo numaralarını çözümleyen yardımcı bir yöntemdir. Bu yöntem, siparişlerdeki tablo kimliklerini alır ve ilgili tablo numaralarını getirir.
        /// </summary>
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
            if (input.CampaignId.HasValue)
            {
                campaignFacts = campaignFacts.Where(f => f.Line.CampaignId == input.CampaignId.Value).ToList();
            }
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

        private static DateOnly ComputeBusinessDate(DateTime at, int dayStartHour)
        {
            return DateOnly.FromDateTime(at.TimeOfDay < TimeSpan.FromHours(dayStartHour) ? at.AddDays(-1) : at);
        }

        private static CampaignUsageItemDto BuildCampaignItem(
            Guid campaignId, Campaign? campaign, List<(OrderLine Line, DateOnly BusinessDate)> facts)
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

        /// <summary>
        /// Marj KDV HARİÇ net ciro üzerinden.
        /// </summary>
        private static CampaignFinancialsDto BuildFinancials(List<OrderLine> lines)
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

        private static TypeSummaryItemDto BuildTypeSummaryItem(string type, IEnumerable<OrderLine> lines)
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

        /// <summary>
        /// Verilen siparişler için personel davranışını analiz eden yardımcı bir yöntemdir. Bu yöntem, her personelin siparişlerini gruplar ve siparişlerin iptal, ikram ve zayi oranlarını hesaplar. Ayrıca, bu oranların istatistiksel olarak aykırı değerler olup olmadığını belirler.
        /// </summary>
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

        private static List<VariantIncidentItemDto> BuildVariantIncidents(IEnumerable<OrderLine> lines)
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

        [Authorize(Policy = OrderPermissions.Orders.ViewTableTurnoverReport)]
        public virtual async Task<TableTurnoverReportDto> GetTableTurnoverReportAsync(GetTableTurnoverReportInput input)
        {
            var organizationUnitId = input.OrganizationUnitId
                ?? OrganizationUnitContextGuard.GetRequiredCurrentOrganizationUnitId(_currentOu);

            var (fromDateTime, toDateTime) = await ComputeBusinessDayRangeAsync(organizationUnitId, input.FromBusinessDate, input.ToBusinessDate);
            var rangeMinutes = (decimal)(toDateTime - fromDateTime).TotalMinutes;
            var longSessionThresholdMinutes = await SettingProvider.GetAsync<int>(OrderSettings.LongDineInSessionThresholdMinutes);

            var tables = await _tableRepository.GetListAsync(t => t.OrganizationUnitId == organizationUnitId);
            if (input.TableId.HasValue) tables = tables.Where(t => t.Id == input.TableId.Value).ToList();
            if (!string.IsNullOrWhiteSpace(input.Zone)) tables = tables.Where(t => t.Zone == input.Zone).ToList();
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
                StillOpenSessionCount = tableFacts.Sum(f => f.StillOpenCount),
                OutlierSessions = orders.Where(o => o.ClosedAt.HasValue && (o.ClosedAt.Value - o.CreationTime).TotalMinutes > longSessionThresholdMinutes).Select(o => { var table = tables.First(t => t.Id == o.TableId!.Value); return new LongTableSessionDto { OrderId = o.Id, OrderNumber = o.OrderNumber, TableNumber = table.Number, Zone = table.Zone, OpenedAt = o.CreationTime, ClosedAt = o.ClosedAt!.Value, SessionMinutes = RoundMinutes((decimal)(o.ClosedAt.Value - o.CreationTime).TotalMinutes), Revenue = o.TotalAmount }; }).OrderByDescending(x => x.SessionMinutes).ToList()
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

        /// <summary>
        /// TableTurnoverReportDto oluşturmak için kullanılan yardımcı bir sınıftır. Bu sınıf, her bir masanın sipariş sayısı, hâlâ açık olan sipariş sayısı, gelir ve oturum süreleri gibi bilgileri içerir. Ayrıca, normal oturum süreleri ve aykırı oturum sürelerini ayrı listelerde tutar.
        /// </summary>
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
            Table table, List<OrderEntity> tableOrders, int longSessionThresholdMinutes, Dictionary<int, decimal> hourlyMinutes)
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

        /// <summary>
        /// Bir oturumun [start,end) aralığını takvim SAATİ dilimlerine böler (ör. 19:45-21:15 -&gt; 19:15dk, 20:60dk, 21:15dk); gece yarısını/çoklu günü doğal olarak destekler.
        /// </summary>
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
                .Where(p => !input.StaffUserId.HasValue || p.ReceivedByUserId == input.StaffUserId.Value)
                .Where(p => !input.Hour.HasValue || p.PaidAt.Hour == input.Hour.Value)
                .ToList();

            var totalTipAmount = payments.Sum(p => p.Tip);
            // Personel/saat filtresinde bahşiş oranının paydası da aynı kapsamdaki ödeme alınmış
            // siparişlerdir; aksi halde daraltılmış bahşiş, tüm dönemin cirosuna bölünürdü.
            var filteredOrderIds = payments.Select(p => p.OrderId).ToHashSet();
            var totalRevenue = orders.Where(o => filteredOrderIds.Contains(o.Id)).Sum(o => o.TotalAmount);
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
            if (input.StaffUserId.HasValue)
            {
                staffIds = staffIds.Where(id => id == input.StaffUserId.Value).ToList();
            }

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
    }
}
