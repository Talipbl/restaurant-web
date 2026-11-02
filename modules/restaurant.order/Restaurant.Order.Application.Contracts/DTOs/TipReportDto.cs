using System;
using System.Collections.Generic;

namespace Restaurant.Order.Dtos
{
    /// <summary>
    /// Bahşişin ölçümü ve raporlanması (bkz. Payment.Tip). Havuz DAĞITIMI (kıdem/pozisyon/saat
    /// kuralına göre paylaştırma) bilinçli olarak YOK: işletmeye göre çok değişkendir.
    ///
    /// "Kişi" Payment.ReceivedByUserId'dir (ödemeyi/bahşişi TAHSİL EDEN). Garson performans
    /// raporundaki "garson kimliği" belirsizliği burada yoktur: bahşiş bir ÖDEMEYE bağlıdır.
    /// </summary>
    public class TipReportDto
    {
        public decimal TotalTipAmount { get; set; }

        /// <summary>Kapanmış siparişlerin TotalAmount toplamı.</summary>
        public decimal TotalRevenue { get; set; }

        public decimal TipToRevenueRatioPercent { get; set; }

        public List<PaymentTypeTipItemDto> ByPaymentType { get; set; } = new();

        public List<StaffTipItemDto> ByStaff { get; set; } = new();

        /// <summary>
        /// Saat dilimi (0-23) bazında. Vardiya (Shift) kavramı modellenmediği için (CashSession kişisel
        /// bir kasiyer oturumudur) saat dilimi bu eksenin YERİNE geçer.
        /// </summary>
        public List<HourlyTipItemDto> ByHour { get; set; } = new();

        /// <summary>Yalnızca Cash tipi ödemelerin bahşiş toplamı - bkz. CashTipCountsTowardCashRegister.</summary>
        public decimal CashTipAmount { get; set; }

        /// <summary>
        /// bkz. Jira kuralı "nakit bahşişin kasaya dahil edilip edilmediği raporda NET görünmeli" -
        /// SharedSettings.TipsCountTowardCash'in rapor ANINDAKİ değerinin bir görüntüsü (bkz.
        /// CashSessionAppService.CloseAsync - AYNI ayar, kasa mutabakatı formülünde kullanılıyor).
        /// </summary>
        public bool CashTipCountsTowardCashRegister { get; set; }
    }

    public class PaymentTypeTipItemDto
    {
        /// <summary>PaymentType enum değeri.</summary>
        public int PaymentType { get; set; }

        public decimal TipAmount { get; set; }

        public int PaymentCount { get; set; }
    }

    public class StaffTipItemDto
    {
        /// <summary>bkz. Payment.ReceivedByUserId - null, kasiyeri kaydedilmemiş eski ödemeler için "Bilinmiyor" anlamına gelir, sahte bir kullanıcıya atanmaz.</summary>
        public Guid? StaffUserId { get; set; }

        public decimal TipAmount { get; set; }

        public int PaymentCount { get; set; }
    }

    public class HourlyTipItemDto
    {
        /// <summary>0-23.</summary>
        public int Hour { get; set; }

        public decimal TipAmount { get; set; }
    }

    /// <summary>bkz. GetCashSessionReportInput İLE AYNI iş günü aralığı deseni.</summary>
    public class GetTipReportInput
    {
        public Guid? OrganizationUnitId { get; set; }

        public DateOnly FromBusinessDate { get; set; }

        public DateOnly ToBusinessDate { get; set; }

        /// <summary>Ödemeyi tahsil eden kullanıcı. Boşsa tüm kullanıcılar.</summary>
        public Guid? StaffUserId { get; set; }

        /// <summary>Ödeme saati (0-23). Ayrı vardiya modeli olmadığından vardiya ekseni olarak kullanılır.</summary>
        public int? Hour { get; set; }
    }
}
