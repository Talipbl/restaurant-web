using System;
using System.Collections.Generic;

namespace Restaurant.Order.Dtos
{
    /// <summary>
    /// bkz. REST-225 - İptal(Voided)/İkram(Comp)/Zayi(Waste) satırlarının yönetsel denetimi. Faz 1'in
    /// üç ayrı stok-etkisi kararının (İptal: hareket yok, İkram/Zayi: stok geri gelmez) yönetsel
    /// karşılığı - tek toplam rakama ASLA indirgenmez (bkz. sınıf altı ByType). "Kişi" HER YERDE
    /// Order.CreatorId'dir (adisyonu AÇAN kullanıcı, REST-221) - satırı FİİLEN kim işaretledi
    /// (buton tıklayan) AYRI bir alan olarak İZLENMİYOR; Jira'nın "bu garsonun adisyonlarının %8'i"
    /// ifadesi zaten adisyon SAHİBİNİ kastediyor, bu yüzden BİLİNÇLİ olarak OrderLine'a yeni bir
    /// alan/migration eklenmedi.
    /// </summary>
    public class VoidCompWasteReportDto
    {
        public List<TypeSummaryItemDto> ByType { get; set; } = new();

        public List<WasteReasonSummaryItemDto> ByWasteReason { get; set; } = new();

        /// <summary>bkz. Jira kuralı - MUTLAK sayı değil, kişinin KENDİ adisyon hacmine göre ORAN.</summary>
        public List<StaffBehaviorItemDto> ByStaff { get; set; } = new();

        public List<VariantIncidentItemDto> TopCompVariants { get; set; } = new();

        public List<VariantIncidentItemDto> TopWasteVariants { get; set; } = new();
    }

    public class TypeSummaryItemDto
    {
        /// <summary>"Voided" | "Comp" | "Waste".</summary>
        public string Type { get; set; } = string.Empty;

        public int LineCount { get; set; }

        /// <summary>bkz. GetBusinessDaySalesSummaryAsync GrossLineAmount İLE AYNI formül - indirimsiz brüt (bu satırların LineTotal'ı 0'dır, "değeri ne olurdu" sorusu için ayrı hesaplanır).</summary>
        public decimal Amount { get; set; }
    }

    public class WasteReasonSummaryItemDto
    {
        /// <summary>WasteReason enum değeri.</summary>
        public int WasteReason { get; set; }

        public int LineCount { get; set; }

        public decimal Amount { get; set; }
    }

    public class StaffBehaviorItemDto
    {
        /// <summary>bkz. Order.CreatorId (audit) - ham Guid, isim çözümü YAPILMAZ (bkz. OrderReportListItemDto.OpenedByUserId İLE AYNI ilke).</summary>
        public Guid StaffUserId { get; set; }

        public int TotalOrderCount { get; set; }

        public int VoidedOrderCount { get; set; }

        public int CompOrderCount { get; set; }

        public int WasteOrderCount { get; set; }

        /// <summary>VoidedOrderCount / TotalOrderCount * 100.</summary>
        public decimal VoidedRatio { get; set; }

        public decimal CompRatio { get; set; }

        public decimal WasteRatio { get; set; }

        /// <summary>bkz. Jira kuralı "sıra dışı davranış vurgusu" - ilgili oran, RAPORDAKİ diğer personelin ORTALAMASI + 1 standart sapmanın üzerindeyse true (bkz. BuildOutlierFlags).</summary>
        public bool IsVoidedOutlier { get; set; }

        public bool IsCompOutlier { get; set; }

        public bool IsWasteOutlier { get; set; }
    }

    public class VariantIncidentItemDto
    {
        public Guid ProductVariantId { get; set; }

        public string? ProductVariantName { get; set; }

        public int LineCount { get; set; }

        public decimal Amount { get; set; }
    }

    /// <summary>bkz. GetCashSessionReportInput (REST-220) İLE AYNI iş günü aralığı deseni.</summary>
    public class GetVoidCompWasteReportInput
    {
        public Guid? OrganizationUnitId { get; set; }

        public DateOnly FromBusinessDate { get; set; }

        public DateOnly ToBusinessDate { get; set; }

        /// <summary>Order.CreatorId'ye göre filtreler (bkz. sınıf üstü açıklaması - "kişi" = adisyonu açan).</summary>
        public Guid? StaffUserId { get; set; }
    }
}
