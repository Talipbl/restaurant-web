using System;
using System.Collections.Generic;

namespace Restaurant.Order.Dtos
{
    /// <summary>
    /// bkz. REST-228 - kampanya bazında kullanım/indirim/marj kırılımı. GetDiscountMarginReportAsync
    /// (REST-185/REST-186 dashboard'unun kaynağı) İLE FARKI: o TOPLAM tek bir sayı döner, bu KAMPANYA
    /// BAZINDA kırar - "hangi kampanya işe yarıyor" sorusuna cevap verir. Manuel indirim (CampaignId=
    /// null, DiscountAmount&gt;0) ve hiç indirimsiz satışlar (baseline/karşılaştırma) kampanyalardan
    /// AYRI raporlanır (bkz. Jira kuralı - "biri politika, diğeri personel kararı").
    /// </summary>
    public class CampaignUsageReportDto
    {
        public List<CampaignUsageItemDto> Campaigns { get; set; } = new();

        /// <summary>CampaignId=null ama DiscountAmount&gt;0 olan satırlar (personel elle indirim uyguladı).</summary>
        public CampaignFinancialsDto ManualDiscounts { get; set; } = new();

        /// <summary>Hiç indirim almamış satırlar - kampanya/manuel indirimin marja etkisini ölçmek için karşılaştırma tabanı.</summary>
        public CampaignFinancialsDto NoDiscount { get; set; } = new();
    }

    /// <summary>bkz. CampaignUsageReportDto - MarginPercent KDV HARİÇ net ciro üzerinden (REST-181 kuralı).</summary>
    public class CampaignFinancialsDto
    {
        /// <summary>bkz. Jira "kullanım adedi" - indirim REST-204'te satır bazında pro-rata dağıtıldığından, ATOMİK birim satırdır (sipariş DEĞİL).</summary>
        public int LineCount { get; set; }

        public decimal DiscountAmount { get; set; }

        public decimal NetRevenueExcludingVat { get; set; }

        public decimal Cost { get; set; }

        public decimal MarginPercent { get; set; }
    }

    public class CampaignUsageItemDto
    {
        public Guid CampaignId { get; set; }

        public string CampaignName { get; set; } = string.Empty;

        /// <summary>Kampanya tanımından - "bitiminde satış düşüşü" AC'sini DailyTrend ile birlikte okumak için (bkz. Jira kural).</summary>
        public DateTime? ValidFrom { get; set; }

        public DateTime? ValidTo { get; set; }

        public CampaignFinancialsDto Financials { get; set; } = new();

        /// <summary>En çok satan varyantlar, NetRevenueExcludingVat'a göre azalan.</summary>
        public List<CampaignVariantUsageDto> TopVariants { get; set; } = new();

        /// <summary>İş günü bazında kullanım eğilimi, tarihe göre artan.</summary>
        public List<CampaignDailyUsageDto> DailyTrend { get; set; } = new();
    }

    public class CampaignVariantUsageDto
    {
        public Guid ProductVariantId { get; set; }

        public string? ProductVariantName { get; set; }

        public decimal Quantity { get; set; }

        public decimal NetRevenueExcludingVat { get; set; }
    }

    public class CampaignDailyUsageDto
    {
        public DateOnly BusinessDate { get; set; }

        public int UsageCount { get; set; }

        public decimal DiscountAmount { get; set; }
    }

    /// <summary>bkz. GetCashSessionReportInput (REST-220) İLE AYNI iş günü aralığı deseni.</summary>
    public class GetCampaignUsageReportInput
    {
        public Guid? OrganizationUnitId { get; set; }

        public DateOnly FromBusinessDate { get; set; }

        public DateOnly ToBusinessDate { get; set; }

        /// <summary>SalesChannel enum değeri.</summary>
        public int? SalesChannel { get; set; }

        /// <summary>Yalnız seçili kampanyanın satırları. Manuel indirim ve indirimsiz karşılaştırma setleri korunur.</summary>
        public Guid? CampaignId { get; set; }
    }
}
