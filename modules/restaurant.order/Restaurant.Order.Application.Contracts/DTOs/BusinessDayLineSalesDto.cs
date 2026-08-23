using System;
using System.Collections.Generic;

namespace Restaurant.Order.Dtos
{
    /// <summary>
    /// bkz. REST-222 - satış raporunun HAM (satır bazlı) veri kaynağı. BusinessDaySalesSummaryDto
    /// (REST-219) BİLEREK DEĞİŞTİRİLMEDİ (o DTO'nun tüketicisi olan DayEndReportGenerator'ı
    /// bozmamak için) - bu yeni, PARALEL bir sorgu. Gruplama (varyant/departman/kategori/servis
    /// tipi/kanal ekseni) BİLEREK burada YAPILMAZ - Order modülü Department/Category kavramlarını
    /// bilmez (cross-module); çağıran taraf (Shared.SalesReportAppService) bu HAM satırları
    /// istediği eksende gruplar.
    /// </summary>
    public class BusinessDayLineSalesDto
    {
        public List<OrderLineSaleFactDto> Lines { get; set; } = new();

        public List<ModifierSaleFactDto> ModifierSelections { get; set; } = new();
    }

    /// <summary>
    /// bkz. BusinessDayLineSalesDto - kapanmış siparişlerin HER satırı (durumu ne olursa olsun,
    /// GetBusinessDaySalesSummaryAsync'teki allLines İLE AYNI kapsam). Category BİLEREK "Sold" /
    /// "Comp" / "Waste" / "Voided" gibi bir METİN etiketi olarak taşınır (Order.Entities.
    /// OrderLineStatus enum'unu Shared modülüne SIZDIRMAMAK için) - bkz. Jira kuralı "İptal/İkram/
    /// Zayi satırları adet toplamına dahil edilmez, ayrı sütunda gösterilir".
    /// </summary>
    public class OrderLineSaleFactDto
    {
        public Guid ProductVariantId { get; set; }

        public string? ProductVariantName { get; set; }

        public decimal Quantity { get; set; }

        /// <summary>bkz. GetBusinessDaySalesSummaryAsync GrossLineAmount İLE AYNI formül - indirimsiz brüt.</summary>
        public decimal GrossAmount { get; set; }

        /// <summary>LineTotal - TaxAmount (bkz. GetDiscountMarginReportAsync'teki AYNI formül).</summary>
        public decimal NetExcludingVatAmount { get; set; }

        public decimal DiscountAmount { get; set; }

        /// <summary>ServiceType enum değeri.</summary>
        public int ServiceType { get; set; }

        /// <summary>SalesChannel enum değeri.</summary>
        public int SalesChannel { get; set; }

        /// <summary>"Sold" (Delivered) | "Comp" | "Waste" | "Voided".</summary>
        public string Category { get; set; } = string.Empty;
    }

    /// <summary>
    /// bkz. BusinessDayLineSalesDto - satırın Quantity'si kadar (adet başına seçim, bkz.
    /// OrderLine.ModifierChargeAmount'ın AYNI "adet başına" felsefesi). Yalnızca SATILAN (Category=
    /// "Sold") satırlardaki seçimler dahildir - bir İkram'da seçilen modifier "en çok tercih edilen"
    /// sayımını çarpıtmamalı.
    /// </summary>
    public class ModifierSaleFactDto
    {
        public Guid ModifierOptionId { get; set; }

        public Guid ModifierGroupId { get; set; }

        public string Name { get; set; } = string.Empty;

        public decimal Quantity { get; set; }
    }
}
