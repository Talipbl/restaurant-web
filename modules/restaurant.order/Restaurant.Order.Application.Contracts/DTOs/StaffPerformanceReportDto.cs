using System;
using System.Collections.Generic;

namespace Restaurant.Order.Dtos
{
    /// <summary>
    /// bkz. REST-223 - garson performans raporu. "Garson" kimliği HER YERDE (bahşiş hariç, bkz.
    /// StaffPerformanceItemDto.TipAmount) Order.CreatorId'dir (adisyonu AÇAN kullanıcı) - bu
    /// BİLİNÇLİ olarak bir YAKLAŞIKLIKTIR (bkz. StaffIdentityNote): adisyon vardiya değişiminde
    /// devredilebilir, bir masaya birden fazla garson servis yapabilir. Order'a devredilebilir,
    /// izlenebilir bir "sorumlu garson" alanı eklemek (Jira'nın önerdiği alternatif) adisyon devri
    /// diye YENİ bir domain akışı gerektirir - bu raporun kapsamı BİLİNÇLİ olarak buna genişletilmedi
    /// (REST-217 ile birlikte ayrı planlanmalı).
    ///
    /// "Kişi başı ortalama harcama" metriği BİLİNÇLİ olarak YOK - bu sistemde misafir/kuver sayısı
    /// hiç takip edilmiyor (bkz. DayEndReportSalesSectionDto.AveragePerPerson İLE AYNI karar,
    /// REST-219). "Üst satış" göstergesi de kategori bazlı "tatlı/içecek oranı" DEĞİL, genel
    /// "adisyon başına ortalama modifier sayısı" olarak BASİTLEŞTİRİLDİ - ProductCategory'de
    /// "tatlı/içecek" sınıflandırması yok.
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

        /// <summary>KDV hariç net ciro (REST-181 kuralı).</summary>
        public decimal TotalRevenue { get; set; }

        public decimal AverageOrderAmount { get; set; }

        /// <summary>bkz. sınıf üstü açıklaması - üst satış göstergesinin basitleştirilmiş hali.</summary>
        public decimal AverageModifiersPerOrder { get; set; }

        /// <summary>Adisyonlarının yüzde kaçında en az bir İkram satırı var - MUTLAK SAYI DEĞİL (bkz. REST-225'teki AYNI oran ilkesi).</summary>
        public decimal CompRatio { get; set; }

        public decimal VoidedRatio { get; set; }

        /// <summary>Adisyonlarının yüzde kaçında en az bir indirimli satır var (kampanya + manuel, ayrım REST-228'dedir).</summary>
        public decimal DiscountRatio { get; set; }

        /// <summary>bkz. Payment.ReceivedByUserId (REST-227 İLE AYNI kimlik) - Order.CreatorId'den FARKLI bir popülasyon olabilir.</summary>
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

    /// <summary>bkz. GetCashSessionReportInput (REST-220) İLE AYNI iş günü aralığı deseni.</summary>
    public class GetStaffPerformanceReportInput
    {
        public Guid? OrganizationUnitId { get; set; }

        public DateOnly FromBusinessDate { get; set; }

        public DateOnly ToBusinessDate { get; set; }

        /// <summary>bkz. Jira "vardiya filtresi" - bu sistemde ayrı bir Vardiya (Shift) kavramı YOK; CashSession (REST-216) en yakın karşılık. Verilirse yalnızca o oturumda ÖDEMESİ olan adisyonlar dahil edilir.</summary>
        public Guid? CashSessionId { get; set; }

        public Guid? StaffUserId { get; set; }
    }
}
