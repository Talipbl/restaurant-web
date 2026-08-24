using Microsoft.AspNetCore.Authorization;
using Restaurant.Order.Dtos;
using Restaurant.Order.Services;
using Restaurant.Products.Dtos;
using Restaurant.Products.Services;
using Restaurant.Shared.Data;
using Restaurant.Shared.Dtos;
using Restaurant.Shared.Permissions;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using Volo.Abp.Application.Services;

namespace Restaurant.Shared.Organizations
{
    /// <summary>
    /// bkz. REST-222 - DayEndReportGenerator (REST-219) İLE AYNI cross-module şekli (Order'dan ham
    /// satış, Product'tan Department/Category/Combo bileşen metadata'sı) ama BİLİNÇLİ olarak
    /// DayEndReportGenerator'ın AKSİNE gerçek bir AppService'tir - burada kalıcılaştırılan bir
    /// "belge" yok, her çağrıda YENİDEN hesaplanan canlı bir rapor (CashSessionAppService.
    /// GetSessionReportAsync İLE AYNI felsefe).
    /// </summary>
    public class SalesReportAppService : AppService, ISalesReportAppService
    {
        private readonly IOrderReportAppService _orderReportAppService;
        private readonly IDepartmentAppService _departmentAppService;
        private readonly IProductCategoryAppService _productCategoryAppService;
        private readonly IProductVariantsAppService _productVariantsAppService;
        private readonly BusinessDayManager _businessDayManager;
        private readonly ICurrentOrganizationUnit _currentOu;

        public SalesReportAppService(
            IOrderReportAppService orderReportAppService,
            IDepartmentAppService departmentAppService,
            IProductCategoryAppService productCategoryAppService,
            IProductVariantsAppService productVariantsAppService,
            BusinessDayManager businessDayManager,
            ICurrentOrganizationUnit currentOu)
        {
            _orderReportAppService = orderReportAppService;
            _departmentAppService = departmentAppService;
            _productCategoryAppService = productCategoryAppService;
            _productVariantsAppService = productVariantsAppService;
            _businessDayManager = businessDayManager;
            _currentOu = currentOu;
        }

        [Authorize(Policy = SharedPermissions.SalesReport.View)]
        public virtual async Task<SalesReportDto> GetAsync(GetSalesReportInput input)
        {
            var lineSales = await GetLineSalesAsync(input);
            lineSales = await ApplyFiltersAsync(lineSales, input);
            return await BuildReportAsync(lineSales);
        }

        /// <summary>
        /// bkz. REST-222 kabul kriteri "Kombo tek kalem sayılır; bileşen dağılımı ayrı görünüm" -
        /// StockMode=Composite kavramı Order'a SIZDIRILMADIĞINDAN (Order, Product'ın stok davranışını
        /// bilmez), "hangi satılan varyantlar kombo" sorusu burada, satılan HER varyant için
        /// GetComponentsAsync çağrılıp boş dönenlerin (kombo OLMAYAN) elenmesiyle cevaplanır -
        /// GetVariantDepartmentsAsync/GetVariantCategoriesAsync'teki toplu-sorgu deseninin AKSİNE,
        /// Product tarafında "hangileri kombo" için toplu bir sorgu YOK; bir iş gününde satılan
        /// benzersiz varyant sayısı (genelde düşük) için N ayrı çağrı kabul edilebilir bir bedel.
        /// </summary>
        [Authorize(Policy = SharedPermissions.SalesReport.View)]
        public virtual async Task<List<ComboComponentBreakdownDto>> GetComboComponentBreakdownAsync(GetSalesReportInput input)
        {
            var organizationUnitId = ResolveOrganizationUnitId(input.OrganizationUnitId);
            var lineSales = await GetLineSalesAsync(input);

            var soldByVariant = lineSales.Lines
                .Where(l => l.Category == "Sold")
                .GroupBy(l => l.ProductVariantId)
                .ToDictionary(g => g.Key, g => (Quantity: g.Sum(l => l.Quantity), Name: g.First().ProductVariantName));

            var result = new List<ComboComponentBreakdownDto>();
            foreach (var (variantId, sold) in soldByVariant)
            {
                var components = await _productVariantsAppService.GetComponentsAsync(variantId, organizationUnitId);
                if (components.Count == 0)
                {
                    continue;
                }

                result.Add(new ComboComponentBreakdownDto
                {
                    ComboVariantId = variantId,
                    ComboVariantName = sold.Name,
                    ComboSoldQuantity = sold.Quantity,
                    Components = components.Select(c => new ComboComponentAmountDto
                    {
                        ComponentVariantId = c.ComponentProductVariantId,
                        ComponentVariantName = c.ComponentProductVariantName,
                        TotalQuantity = sold.Quantity * c.Quantity
                    }).ToList()
                });
            }

            return result.OrderByDescending(r => r.ComboSoldQuantity).ToList();
        }

        [Authorize(Policy = SharedPermissions.SalesReport.View)]
        public virtual async Task<byte[]> ExportAsync(GetSalesReportInput input)
        {
            var report = await GetAsync(input);
            return Encoding.UTF8.GetBytes(BuildCsv(report));
        }

        private async Task<BusinessDayLineSalesDto> GetLineSalesAsync(GetSalesReportInput input)
        {
            var organizationUnitId = ResolveOrganizationUnitId(input.OrganizationUnitId);
            var (fromDateTime, toDateTime) = await ComputeBusinessDayRangeAsync(organizationUnitId, input.FromBusinessDate, input.ToBusinessDate);

            return await _orderReportAppService.GetBusinessDayLineSalesAsync(organizationUnitId, fromDateTime, toDateTime);
        }

        private async Task<BusinessDayLineSalesDto> ApplyFiltersAsync(BusinessDayLineSalesDto source, GetSalesReportInput input)
        {
            var lines = source.Lines.AsEnumerable();
            if (input.ProductVariantId.HasValue) lines = lines.Where(l => l.ProductVariantId == input.ProductVariantId.Value);
            if (input.ServiceType.HasValue) lines = lines.Where(l => l.ServiceType == input.ServiceType.Value);
            if (input.DepartmentId.HasValue)
            {
                var ids = source.Lines.Select(l => l.ProductVariantId).Distinct().ToList();
                var departments = (await _departmentAppService.GetVariantDepartmentsAsync(ids)).ToDictionary(x => x.ProductVariantId);
                lines = lines.Where(l => departments.GetValueOrDefault(l.ProductVariantId)?.DepartmentId == input.DepartmentId.Value);
            }
            return new BusinessDayLineSalesDto { Lines = lines.ToList(), ModifierSelections = source.ModifierSelections };
        }

        private async Task<(DateTime FromDateTime, DateTime ToDateTime)> ComputeBusinessDayRangeAsync(
            Guid organizationUnitId, DateOnly fromBusinessDate, DateOnly toBusinessDate)
        {
            var dayStartHour = await _businessDayManager.GetDayStartHourAsync(organizationUnitId);

            var fromDateTime = fromBusinessDate.ToDateTime(TimeOnly.MinValue).AddHours(dayStartHour);
            var toDateTime = toBusinessDate.AddDays(1).ToDateTime(TimeOnly.MinValue).AddHours(dayStartHour);

            return (fromDateTime, toDateTime);
        }

        private Guid ResolveOrganizationUnitId(Guid? organizationUnitId)
        {
            return organizationUnitId ?? OrganizationUnitContextGuard.GetRequiredCurrentOrganizationUnitId(_currentOu);
        }

        /// <summary>bkz. REST-224 - gün×saat ısı haritası. Order.GetHourlyDensityFactsAsync'ten (ham gerçekler) gelen veriyi Department'ı bilen bu tarafta beş görünüme çevirir.</summary>
        [Authorize(Policy = SharedPermissions.SalesReport.ViewDensity)]
        public virtual async Task<HourlyDensityReportDto> GetHourlyDensityReportAsync(GetHourlyDensityReportInput input)
        {
            var organizationUnitId = ResolveOrganizationUnitId(input.OrganizationUnitId);
            var (fromDateTime, toDateTime) = await ComputeBusinessDayRangeAsync(organizationUnitId, input.FromBusinessDate, input.ToBusinessDate);

            var facts = await _orderReportAppService.GetHourlyDensityFactsAsync(organizationUnitId, fromDateTime, toDateTime);

            if (input.ServiceType.HasValue)
            {
                facts.Orders = facts.Orders.Where(o => o.ServiceType == input.ServiceType.Value).ToList();
                facts.Lines = facts.Lines.Where(l => l.ServiceType == input.ServiceType.Value).ToList();
            }

            var variantIds = facts.Lines.Select(l => l.ProductVariantId).Distinct().ToList();
            var departmentByVariant = (await _departmentAppService.GetVariantDepartmentsAsync(variantIds))
                .ToDictionary(d => d.ProductVariantId);

            return new HourlyDensityReportDto
            {
                Heatmap = BuildHeatmap(facts.Orders, facts.Lines),
                ByDepartmentHour = BuildDepartmentHourly(facts.Lines, departmentByVariant),
                ByServiceTypeHour = BuildServiceTypeHourly(facts.Orders),
                BySalesChannelHour = BuildSalesChannelHourly(facts.Orders),
                PreviousPeriodComparison = await BuildPreviousPeriodComparisonAsync(organizationUnitId, input.FromBusinessDate, input.ToBusinessDate, facts.Orders, input.ServiceType)
            };
        }

        [Authorize(Policy = SharedPermissions.SalesReport.ViewDensity)]
        public virtual async Task<byte[]> ExportHourlyDensityReportAsync(GetHourlyDensityReportInput input)
        {
            var report = await GetHourlyDensityReportAsync(input);
            return Encoding.UTF8.GetBytes(BuildHourlyDensityCsv(report));
        }

        /// <summary>
        /// bkz. Jira "yoğunluk zirveleri ve ölü saatler" - dolu 7x24=168 hücrelik BOŞ kombinasyonlar
        /// DAHİL tam matris kurulur (satılmayan bir saat dilimi "yok" değil "0 adet"tir); ortalama
        /// + 1 std sapmanın üzerindekiler zirve, altındakiler ölü olarak işaretlenir - REST-225/226'daki
        /// AYNI istatistiksel eşik deseni.
        /// </summary>
        private static List<HeatmapCellDto> BuildHeatmap(List<OrderDensityFactDto> orders, List<LineDensityFactDto> lines)
        {
            var cells = new List<HeatmapCellDto>();
            for (var day = 0; day < 7; day++)
            {
                for (var hour = 0; hour < 24; hour++)
                {
                    var cellOrders = orders.Where(o => o.DayOfWeek == day && o.Hour == hour).ToList();
                    var cellLines = lines.Where(l => l.DayOfWeek == day && l.Hour == hour).ToList();
                    cells.Add(new HeatmapCellDto
                    {
                        DayOfWeek = day,
                        Hour = hour,
                        OrderCount = cellOrders.Count,
                        SoldQuantity = cellLines.Sum(l => l.Quantity),
                        NetRevenueExcludingVat = cellOrders.Sum(o => o.NetRevenueExcludingVat)
                    });
                }
            }

            var counts = cells.Select(c => (decimal)c.OrderCount).ToList();
            var average = counts.Average();
            var variance = counts.Sum(v => (v - average) * (v - average)) / counts.Count;
            var stdDev = (decimal)Math.Sqrt((double)variance);
            var peakThreshold = average + stdDev;
            var deadThreshold = average - stdDev;

            foreach (var cell in cells)
            {
                cell.IsPeak = cell.OrderCount > peakThreshold;
                cell.IsDead = cell.OrderCount < deadThreshold;
            }

            return cells;
        }

        private static List<DepartmentHourlyItemDto> BuildDepartmentHourly(
            List<LineDensityFactDto> lines, Dictionary<Guid, VariantDepartmentDto> departmentByVariant)
        {
            return lines
                .GroupBy(l =>
                {
                    var department = departmentByVariant.GetValueOrDefault(l.ProductVariantId);
                    return (DepartmentId: department?.DepartmentId, DepartmentName: department?.DepartmentName, l.Hour);
                })
                .Select(g => new DepartmentHourlyItemDto
                {
                    DepartmentId = g.Key.DepartmentId,
                    DepartmentName = g.Key.DepartmentName,
                    Hour = g.Key.Hour,
                    NetRevenueExcludingVat = g.Sum(l => l.NetRevenueExcludingVat)
                })
                .OrderBy(d => d.DepartmentName).ThenBy(d => d.Hour)
                .ToList();
        }

        private static List<ServiceTypeHourlyItemDto> BuildServiceTypeHourly(List<OrderDensityFactDto> orders)
        {
            return orders
                .GroupBy(o => new { o.ServiceType, o.Hour })
                .Select(g => new ServiceTypeHourlyItemDto
                {
                    ServiceType = g.Key.ServiceType,
                    Hour = g.Key.Hour,
                    OrderCount = g.Count(),
                    NetRevenueExcludingVat = g.Sum(o => o.NetRevenueExcludingVat)
                })
                .OrderBy(s => s.ServiceType).ThenBy(s => s.Hour)
                .ToList();
        }

        private static List<SalesChannelHourlyItemDto> BuildSalesChannelHourly(List<OrderDensityFactDto> orders)
        {
            return orders
                .GroupBy(o => new { o.SalesChannel, o.Hour })
                .Select(g => new SalesChannelHourlyItemDto
                {
                    SalesChannel = g.Key.SalesChannel,
                    Hour = g.Key.Hour,
                    OrderCount = g.Count(),
                    NetRevenueExcludingVat = g.Sum(o => o.NetRevenueExcludingVat)
                })
                .OrderBy(s => s.SalesChannel).ThenBy(s => s.Hour)
                .ToList();
        }

        /// <summary>bkz. Jira "dönem karşılaştırması (bu hafta vs geçen hafta)" - girilen aralıkla AYNI uzunlukta, hemen ÖNCESİNDEKİ dönem.</summary>
        private async Task<PeriodComparisonDto> BuildPreviousPeriodComparisonAsync(
            Guid organizationUnitId, DateOnly fromBusinessDate, DateOnly toBusinessDate, List<OrderDensityFactDto> currentOrders, int? serviceType)
        {
            var lengthDays = toBusinessDate.DayNumber - fromBusinessDate.DayNumber + 1;
            var previousTo = fromBusinessDate.AddDays(-1);
            var previousFrom = previousTo.AddDays(-(lengthDays - 1));

            var (previousFromDateTime, previousToDateTime) = await ComputeBusinessDayRangeAsync(organizationUnitId, previousFrom, previousTo);
            var previousFacts = await _orderReportAppService.GetHourlyDensityFactsAsync(organizationUnitId, previousFromDateTime, previousToDateTime);
            if (serviceType.HasValue)
            {
                previousFacts.Orders = previousFacts.Orders.Where(o => o.ServiceType == serviceType.Value).ToList();
            }

            var currentOrderCount = currentOrders.Count;
            var currentRevenue = currentOrders.Sum(o => o.NetRevenueExcludingVat);
            var previousOrderCount = previousFacts.Orders.Count;
            var previousRevenue = previousFacts.Orders.Sum(o => o.NetRevenueExcludingVat);

            return new PeriodComparisonDto
            {
                CurrentOrderCount = currentOrderCount,
                CurrentNetRevenueExcludingVat = currentRevenue,
                PreviousFromBusinessDate = previousFrom,
                PreviousToBusinessDate = previousTo,
                PreviousOrderCount = previousOrderCount,
                PreviousNetRevenueExcludingVat = previousRevenue,
                OrderCountChangePercent = previousOrderCount == 0
                    ? null
                    : Math.Round((currentOrderCount - previousOrderCount) / (decimal)previousOrderCount * 100, 2, MidpointRounding.AwayFromZero),
                RevenueChangePercent = previousRevenue == 0
                    ? null
                    : Math.Round((currentRevenue - previousRevenue) / previousRevenue * 100, 2, MidpointRounding.AwayFromZero)
            };
        }

        private static string BuildHourlyDensityCsv(HourlyDensityReportDto report)
        {
            var sb = new StringBuilder();
            var ci = CultureInfo.InvariantCulture;

            sb.AppendLine("== ISI HARITASI (GUN x SAAT) ==");
            sb.AppendLine("DayOfWeek,Hour,OrderCount,SoldQuantity,NetRevenueExcludingVat,IsPeak,IsDead");
            foreach (var cell in report.Heatmap)
            {
                sb.AppendLine(string.Join(",",
                    cell.DayOfWeek, cell.Hour, cell.OrderCount, cell.SoldQuantity.ToString(ci), cell.NetRevenueExcludingVat.ToString(ci), cell.IsPeak, cell.IsDead));
            }

            sb.AppendLine();
            sb.AppendLine("== DEPARTMAN x SAAT ==");
            sb.AppendLine("DepartmentName,Hour,NetRevenueExcludingVat");
            foreach (var item in report.ByDepartmentHour)
            {
                sb.AppendLine(string.Join(",", CsvEscape(item.DepartmentName ?? "Atanmamış"), item.Hour, item.NetRevenueExcludingVat.ToString(ci)));
            }

            sb.AppendLine();
            sb.AppendLine("== SERVIS TIPI x SAAT ==");
            sb.AppendLine("ServiceType,Hour,OrderCount,NetRevenueExcludingVat");
            foreach (var item in report.ByServiceTypeHour)
            {
                sb.AppendLine(string.Join(",", item.ServiceType, item.Hour, item.OrderCount, item.NetRevenueExcludingVat.ToString(ci)));
            }

            sb.AppendLine();
            sb.AppendLine("== SATIS KANALI x SAAT ==");
            sb.AppendLine("SalesChannel,Hour,OrderCount,NetRevenueExcludingVat");
            foreach (var item in report.BySalesChannelHour)
            {
                sb.AppendLine(string.Join(",", item.SalesChannel, item.Hour, item.OrderCount, item.NetRevenueExcludingVat.ToString(ci)));
            }

            sb.AppendLine();
            sb.AppendLine("== DONEM KARSILASTIRMASI ==");
            sb.AppendLine("CurrentOrderCount,CurrentNetRevenueExcludingVat,PreviousOrderCount,PreviousNetRevenueExcludingVat,OrderCountChangePercent,RevenueChangePercent");
            var comparison = report.PreviousPeriodComparison;
            sb.AppendLine(string.Join(",",
                comparison.CurrentOrderCount, comparison.CurrentNetRevenueExcludingVat.ToString(ci),
                comparison.PreviousOrderCount, comparison.PreviousNetRevenueExcludingVat.ToString(ci),
                comparison.OrderCountChangePercent?.ToString(ci) ?? string.Empty,
                comparison.RevenueChangePercent?.ToString(ci) ?? string.Empty));

            return sb.ToString();
        }

        private async Task<SalesReportDto> BuildReportAsync(BusinessDayLineSalesDto lineSales)
        {
            var variantIds = lineSales.Lines.Select(l => l.ProductVariantId).Distinct().ToList();

            var departmentByVariant = (await _departmentAppService.GetVariantDepartmentsAsync(variantIds))
                .ToDictionary(d => d.ProductVariantId);
            var categoryByVariant = (await _productCategoryAppService.GetVariantCategoriesAsync(variantIds))
                .ToDictionary(c => c.ProductVariantId);

            return new SalesReportDto
            {
                ByVariant = BuildVariantBreakdown(lineSales.Lines),
                ByDepartment = BuildDepartmentBreakdown(lineSales.Lines, departmentByVariant),
                ByCategory = BuildCategoryBreakdown(lineSales.Lines, categoryByVariant),
                ByServiceType = BuildAxisBreakdown(lineSales.Lines, l => l.ServiceType)
                    .Select(x => new ServiceTypeSalesReportItemDto { ServiceType = x.Key, Amounts = x.Amounts }).ToList(),
                BySalesChannel = BuildAxisBreakdown(lineSales.Lines, l => l.SalesChannel)
                    .Select(x => new SalesChannelSalesReportItemDto { SalesChannel = x.Key, Amounts = x.Amounts }).ToList(),
                TopModifiers = BuildModifierBreakdown(lineSales.ModifierSelections)
            };
        }

        private static List<VariantSalesReportItemDto> BuildVariantBreakdown(List<OrderLineSaleFactDto> lines)
        {
            return lines
                .GroupBy(l => l.ProductVariantId)
                .Select(g => new VariantSalesReportItemDto
                {
                    ProductVariantId = g.Key,
                    ProductVariantName = g.First().ProductVariantName,
                    Amounts = BuildAmounts(g)
                })
                .OrderByDescending(v => v.Amounts.SoldQuantity)
                .ToList();
        }

        private static List<DepartmentSalesReportItemDto> BuildDepartmentBreakdown(
            List<OrderLineSaleFactDto> lines, Dictionary<Guid, VariantDepartmentDto> departmentByVariant)
        {
            return lines
                .GroupBy(l =>
                {
                    var department = departmentByVariant.GetValueOrDefault(l.ProductVariantId);
                    return (DepartmentId: department?.DepartmentId, DepartmentName: department?.DepartmentName);
                })
                .Select(g => new DepartmentSalesReportItemDto
                {
                    DepartmentId = g.Key.DepartmentId,
                    DepartmentName = g.Key.DepartmentName,
                    Amounts = BuildAmounts(g)
                })
                .OrderByDescending(d => d.Amounts.SoldQuantity)
                .ToList();
        }

        private static List<CategorySalesReportItemDto> BuildCategoryBreakdown(
            List<OrderLineSaleFactDto> lines, Dictionary<Guid, VariantCategoryDto> categoryByVariant)
        {
            // bkz. VariantCategoryDto - Product.CategoryId ZORUNLU; çözülemeyen (ör. ürünü silinmiş)
            // bir varyantın satırı sessizce atlanır (GetVariantDepartmentsAsync İLE AYNI "listede
            // olmayan satır yoktur" ilkesi).
            return lines
                .Where(l => categoryByVariant.ContainsKey(l.ProductVariantId))
                .GroupBy(l => categoryByVariant[l.ProductVariantId])
                .Select(g => new CategorySalesReportItemDto
                {
                    CategoryId = g.Key.CategoryId,
                    CategoryName = g.Key.CategoryName,
                    Amounts = BuildAmounts(g)
                })
                .OrderByDescending(c => c.Amounts.SoldQuantity)
                .ToList();
        }

        private static List<(int Key, SalesAmountsDto Amounts)> BuildAxisBreakdown(
            List<OrderLineSaleFactDto> lines, Func<OrderLineSaleFactDto, int> keySelector)
        {
            return lines
                .GroupBy(keySelector)
                .Select(g => (g.Key, BuildAmounts(g)))
                .OrderByDescending(x => x.Item2.SoldQuantity)
                .ToList();
        }

        private static SalesAmountsDto BuildAmounts(IEnumerable<OrderLineSaleFactDto> group)
        {
            var lines = group.ToList();
            var soldLines = lines.Where(l => l.Category == "Sold").ToList();

            return new SalesAmountsDto
            {
                SoldQuantity = soldLines.Sum(l => l.Quantity),
                GrossAmount = soldLines.Sum(l => l.GrossAmount),
                NetExcludingVatAmount = soldLines.Sum(l => l.NetExcludingVatAmount),
                CompQuantity = lines.Where(l => l.Category == "Comp").Sum(l => l.Quantity),
                WasteQuantity = lines.Where(l => l.Category == "Waste").Sum(l => l.Quantity),
                VoidedQuantity = lines.Where(l => l.Category == "Voided").Sum(l => l.Quantity)
            };
        }

        private static List<ModifierSalesReportItemDto> BuildModifierBreakdown(List<ModifierSaleFactDto> modifierSelections)
        {
            return modifierSelections
                .GroupBy(m => new { m.ModifierOptionId, m.Name })
                .Select(g => new ModifierSalesReportItemDto
                {
                    ModifierOptionId = g.Key.ModifierOptionId,
                    Name = g.Key.Name,
                    SelectedQuantity = g.Sum(m => m.Quantity)
                })
                .OrderByDescending(m => m.SelectedQuantity)
                .ToList();
        }

        private static string BuildCsv(SalesReportDto report)
        {
            var sb = new StringBuilder();
            var ci = CultureInfo.InvariantCulture;

            sb.AppendLine("== URUN VARYANTI ==");
            sb.AppendLine("ProductVariantId,ProductVariantName,SoldQuantity,GrossAmount,NetExcludingVatAmount,CompQuantity,WasteQuantity,VoidedQuantity");
            foreach (var item in report.ByVariant)
            {
                sb.AppendLine(string.Join(",",
                    item.ProductVariantId, CsvEscape(item.ProductVariantName ?? string.Empty),
                    item.Amounts.SoldQuantity.ToString(ci), item.Amounts.GrossAmount.ToString(ci),
                    item.Amounts.NetExcludingVatAmount.ToString(ci), item.Amounts.CompQuantity.ToString(ci),
                    item.Amounts.WasteQuantity.ToString(ci), item.Amounts.VoidedQuantity.ToString(ci)));
            }

            sb.AppendLine();
            sb.AppendLine("== DEPARTMAN ==");
            sb.AppendLine("DepartmentName,SoldQuantity,GrossAmount,NetExcludingVatAmount,CompQuantity,WasteQuantity,VoidedQuantity");
            foreach (var item in report.ByDepartment)
            {
                sb.AppendLine(string.Join(",",
                    CsvEscape(item.DepartmentName ?? "Atanmamış"),
                    item.Amounts.SoldQuantity.ToString(ci), item.Amounts.GrossAmount.ToString(ci),
                    item.Amounts.NetExcludingVatAmount.ToString(ci), item.Amounts.CompQuantity.ToString(ci),
                    item.Amounts.WasteQuantity.ToString(ci), item.Amounts.VoidedQuantity.ToString(ci)));
            }

            sb.AppendLine();
            sb.AppendLine("== KATEGORI ==");
            sb.AppendLine("CategoryName,SoldQuantity,GrossAmount,NetExcludingVatAmount,CompQuantity,WasteQuantity,VoidedQuantity");
            foreach (var item in report.ByCategory)
            {
                sb.AppendLine(string.Join(",",
                    CsvEscape(item.CategoryName),
                    item.Amounts.SoldQuantity.ToString(ci), item.Amounts.GrossAmount.ToString(ci),
                    item.Amounts.NetExcludingVatAmount.ToString(ci), item.Amounts.CompQuantity.ToString(ci),
                    item.Amounts.WasteQuantity.ToString(ci), item.Amounts.VoidedQuantity.ToString(ci)));
            }

            sb.AppendLine();
            sb.AppendLine("== SERVIS TIPI ==");
            sb.AppendLine("ServiceType,SoldQuantity,GrossAmount,NetExcludingVatAmount");
            foreach (var item in report.ByServiceType)
            {
                sb.AppendLine(string.Join(",",
                    item.ServiceType, item.Amounts.SoldQuantity.ToString(ci),
                    item.Amounts.GrossAmount.ToString(ci), item.Amounts.NetExcludingVatAmount.ToString(ci)));
            }

            sb.AppendLine();
            sb.AppendLine("== SATIS KANALI ==");
            sb.AppendLine("SalesChannel,SoldQuantity,GrossAmount,NetExcludingVatAmount");
            foreach (var item in report.BySalesChannel)
            {
                sb.AppendLine(string.Join(",",
                    item.SalesChannel, item.Amounts.SoldQuantity.ToString(ci),
                    item.Amounts.GrossAmount.ToString(ci), item.Amounts.NetExcludingVatAmount.ToString(ci)));
            }

            sb.AppendLine();
            sb.AppendLine("== EN COK TERCIH EDILEN MODIFIERLAR ==");
            sb.AppendLine("ModifierOptionId,Name,SelectedQuantity");
            foreach (var item in report.TopModifiers)
            {
                sb.AppendLine(string.Join(",", item.ModifierOptionId, CsvEscape(item.Name), item.SelectedQuantity.ToString(ci)));
            }

            return sb.ToString();
        }

        private static string CsvEscape(string value)
        {
            return value.Contains(',') || value.Contains('"') || value.Contains('\n')
                ? $"\"{value.Replace("\"", "\"\"")}\""
                : value;
        }
    }
}
