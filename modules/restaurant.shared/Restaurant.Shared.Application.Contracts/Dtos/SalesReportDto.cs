using System;
using System.Collections.Generic;

namespace Restaurant.Shared.Dtos
{
    /// <summary>
    /// bkz. REST-222 - "bugün ne sattık" düz dökümü (REST-187 menü mühendisliği analitik aracından
    /// FARKLI - burada kadran/eşik yok, yalnızca beş kırılım ekseni). Order.GetBusinessDayLineSalesAsync
    /// (REST-219'un GetBusinessDaySalesSummaryAsync'i İLE PARALEL, ondan BAĞIMSIZ bir sorgu) ile
    /// gelen ham satırlar, burada (Shared - Department/Category'yi bilen taraf) beş eksende gruplanır.
    /// </summary>
    public class SalesReportDto
    {
        public List<VariantSalesReportItemDto> ByVariant { get; set; } = new();

        public List<DepartmentSalesReportItemDto> ByDepartment { get; set; } = new();

        public List<CategorySalesReportItemDto> ByCategory { get; set; } = new();

        public List<ServiceTypeSalesReportItemDto> ByServiceType { get; set; } = new();

        public List<SalesChannelSalesReportItemDto> BySalesChannel { get; set; } = new();

        /// <summary>En çok tercih edilen modifier seçenekleri, SelectedQuantity'ye göre azalan sırada.</summary>
        public List<ModifierSalesReportItemDto> TopModifiers { get; set; } = new();
    }

    /// <summary>
    /// bkz. SalesReportDto - SoldQuantity/GrossAmount/NetExcludingVatAmount YALNIZCA fiilen SATILAN
    /// (İkram/Zayi/İptal DIŞINDAKİ) satırlardan hesaplanır; Comp/Waste/VoidedQuantity ayrı, brüt
    /// ciroya karışmadan sadece ADET olarak izlenir (bkz. Jira kuralı).
    /// </summary>
    public class SalesAmountsDto
    {
        public decimal SoldQuantity { get; set; }

        public decimal GrossAmount { get; set; }

        public decimal NetExcludingVatAmount { get; set; }

        public decimal CompQuantity { get; set; }

        public decimal WasteQuantity { get; set; }

        public decimal VoidedQuantity { get; set; }
    }

    public class VariantSalesReportItemDto
    {
        public Guid ProductVariantId { get; set; }

        public string? ProductVariantName { get; set; }

        public SalesAmountsDto Amounts { get; set; } = new();
    }

    /// <summary>DepartmentId=null - bkz. VariantDepartmentDto (REST-218/219): "atanmamış" sessizce bir varsayılana düşürülmez, kendi grubunda toplanır.</summary>
    public class DepartmentSalesReportItemDto
    {
        public Guid? DepartmentId { get; set; }

        public string? DepartmentName { get; set; }

        public SalesAmountsDto Amounts { get; set; } = new();
    }

    /// <summary>Product.CategoryId ZORUNLU olduğundan (bkz. VariantCategoryDto) burada "atanmamış" grubu YOKTUR.</summary>
    public class CategorySalesReportItemDto
    {
        public Guid CategoryId { get; set; }

        public string CategoryName { get; set; } = string.Empty;

        public SalesAmountsDto Amounts { get; set; } = new();
    }

    public class ServiceTypeSalesReportItemDto
    {
        /// <summary>ServiceType enum değeri.</summary>
        public int ServiceType { get; set; }

        public SalesAmountsDto Amounts { get; set; } = new();
    }

    public class SalesChannelSalesReportItemDto
    {
        /// <summary>SalesChannel enum değeri.</summary>
        public int SalesChannel { get; set; }

        public SalesAmountsDto Amounts { get; set; } = new();
    }

    public class ModifierSalesReportItemDto
    {
        public Guid ModifierOptionId { get; set; }

        public string Name { get; set; } = string.Empty;

        public decimal SelectedQuantity { get; set; }
    }

    /// <summary>
    /// bkz. REST-222 kabul kriteri "Kombo tek kalem sayılır; bileşen dağılımı ayrı görünüm" - bu
    /// yüzden SalesReportDto.ByVariant'ın İÇİNDE DEĞİL, TAMAMEN AYRI bir uç noktada (bkz.
    /// ISalesReportAppService.GetComboComponentBreakdownAsync) döner.
    /// </summary>
    public class ComboComponentBreakdownDto
    {
        public Guid ComboVariantId { get; set; }

        public string? ComboVariantName { get; set; }

        public decimal ComboSoldQuantity { get; set; }

        public List<ComboComponentAmountDto> Components { get; set; } = new();
    }

    public class ComboComponentAmountDto
    {
        public Guid ComponentVariantId { get; set; }

        public string? ComponentVariantName { get; set; }

        /// <summary>ComboSoldQuantity * bileşenin kombo başına Quantity'si.</summary>
        public decimal TotalQuantity { get; set; }
    }
}
