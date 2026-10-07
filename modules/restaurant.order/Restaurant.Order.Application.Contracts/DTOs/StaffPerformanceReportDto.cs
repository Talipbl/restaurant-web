using System;
using System.Collections.Generic;

namespace Restaurant.Order.Dtos
{
    /// <summary>
    /// Garson performans raporu. "Garson" kimliği (bahşiş hariç) Order.CreatorId'dir, yani adisyonu
    /// AÇAN kullanıcı; bu BİLİNÇLİ bir YAKLAŞIKLIKTIR (bkz. StaffIdentityNote): adisyon vardiyada
    /// devredilebilir, bir masaya birden çok garson bakabilir. "Sorumlu garson" alanı adisyon devri
    /// diye yeni bir domain akışı gerektirir.
    ///
    /// "Kişi başı ortalama harcama" YOK: misafir/kuver sayısı tutulmaz. "Üst satış" göstergesi
    /// "adisyon başına ortalama modifier sayısı"dır, çünkü ProductCategory'de "tatlı/içecek"
    /// sınıflandırması yok.
    /// </summary>
    public class StaffPerformanceReportDto
    {
        /// <summary>bkz. Jira AC "garson kimliğinin kaynağı... yaklaşıklık varsa raporda açıkça belirtiliyor".</summary>
        public string StaffIdentityNote { get; set; } =
            "Garson kimliği Order.CreatorId'den (adisyonu açan kullanıcı) türetilmiştir - YAKLAŞIKTIR. " +
            "Adisyon devri, çoklu servis ve tahsilat/açılış farkı senaryolarında gerçek sorumlu garsonla " +
            "eşleşmeyebilir. Bahşiş tutarı İSTİSNA olarak Payment.ReceivedByUserId'ye (ödemeyi tahsil " +
            "eden) bağlıdır - bkz. REST-227.";

        public List<StaffPerformanceItemDto> ByStaff { get; set; } = new();

        /// <summary>Saat (0-23) bazında toplam adisyon sayısı - bkz. Jira "saat/vardiya bazında dağılım".</summary>
        public List<HourlyOrderCountDto> ByHour { get; set; } = new();
    }

    public class StaffPerformanceItemDto
    {
        public Guid StaffUserId { get; set; }

        /// <summary>Açtığı (Order.CreatorId) kapanmış adisyon sayısı.</summary>
        public int OrderCount { get; set; }

        /// <summary>KDV hariç net ciro.</summary>
        public decimal TotalRevenue { get; set; }

        public decimal AverageOrderAmount { get; set; }

        /// <summary>bkz. sınıf üstü açıklaması - üst satış göstergesinin basitleştirilmiş hali.</summary>
        public decimal AverageModifiersPerOrder { get; set; }

        /// <summary>Adisyonlarının yüzde kaçında en az bir İkram satırı var - MUTLAK SAYI DEĞİL (iptal/ikram/zayi raporuyla aynı oran ilkesi).</summary>
        public decimal CompRatio { get; set; }

        public decimal VoidedRatio { get; set; }

        /// <summary>Adisyonlarının yüzde kaçında en az bir indirimli satır var (kampanya + manuel; ayrım kampanya kullanım raporundadır).</summary>
        public decimal DiscountRatio { get; set; }

        /// <summary>bkz. Payment.ReceivedByUserId (bahşiş raporuyla AYNI kimlik) - Order.CreatorId'den FARKLI bir popülasyon olabilir.</summary>
        public decimal TipAmount { get; set; }

        /// <summary>Tahsil ettiği (ReceivedByUserId) ödemelerin toplam tutarı - TipAmount'ın AYNI popülasyonu, oranın paydası.</summary>
        public decimal CollectedPaymentAmount { get; set; }

        /// <summary>TipAmount / CollectedPaymentAmount * 100 - payda 0 ise null (sahte bir yüzde üretilmez).</summary>
        public decimal? TipToCollectedPaymentRatioPercent { get; set; }
    }

    public class HourlyOrderCountDto
    {
        /// <summary>0-23.</summary>
        public int Hour { get; set; }

        public int OrderCount { get; set; }
    }

    /// <summary>bkz. GetCashSessionReportInput İLE AYNI iş günü aralığı deseni.</summary>
    public class GetStaffPerformanceReportInput
    {
        public Guid? OrganizationUnitId { get; set; }

        public DateOnly FromBusinessDate { get; set; }

        public DateOnly ToBusinessDate { get; set; }

        /// <summary>Vardiya filtresi: ayrı bir Vardiya (Shift) kavramı YOK, CashSession en yakın karşılıktır. Verilirse yalnızca o oturumda ÖDEMESİ olan adisyonlar dahil edilir.</summary>
        public Guid? CashSessionId { get; set; }

        public Guid? StaffUserId { get; set; }
    }
}
