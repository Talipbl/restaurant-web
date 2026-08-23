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
        private readonly IOrderAppService _orderAppService;
        private readonly IDepartmentAppService _departmentAppService;
        private readonly IProductCategoryAppService _productCategoryAppService;
        private readonly IProductVariantsAppService _productVariantsAppService;
        private readonly BusinessDayManager _businessDayManager;
        private readonly ICurrentOrganizationUnit _currentOu;

        public SalesReportAppService(
            IOrderAppService orderAppService,
            IDepartmentAppService departmentAppService,
            IProductCategoryAppService productCategoryAppService,
            IProductVariantsAppService productVariantsAppService,
            BusinessDayManager businessDayManager,
            ICurrentOrganizationUnit currentOu)
        {
            _orderAppService = orderAppService;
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
            var dayStartHour = await _businessDayManager.GetDayStartHourAsync(organizationUnitId);

            var fromDateTime = input.FromBusinessDate.ToDateTime(TimeOnly.MinValue).AddHours(dayStartHour);
            var toDateTime = input.ToBusinessDate.AddDays(1).ToDateTime(TimeOnly.MinValue).AddHours(dayStartHour);

            return await _orderAppService.GetBusinessDayLineSalesAsync(organizationUnitId, fromDateTime, toDateTime);
        }

        private Guid ResolveOrganizationUnitId(Guid? organizationUnitId)
        {
            return organizationUnitId ?? OrganizationUnitContextGuard.GetRequiredCurrentOrganizationUnitId(_currentOu);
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
