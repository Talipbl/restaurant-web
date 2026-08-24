using System;
using System.Collections.Generic;

namespace Restaurant.Order.Dtos
{
    /// <summary>
    /// bkz. REST-227 - bahşişin DOĞRU ÖLÇÜMÜ ve raporlanması. Payment.Tip üstündeki yorumun vaat
    /// ettiği Faz 5 raporu budur. Havuz DAĞITIMI (kıdem/pozisyon/saat kuralına göre paylaştırma)
    /// BİLİNÇLİ olarak KAPSAM DIŞI - işletmeye göre çok değişken, ihtiyaç netleşirse ayrı bir issue
    /// açılmalı (bkz. Jira "Dağıtım (havuz) — kapsam sınırı").
    ///
    /// "Kişi" burada Payment.ReceivedByUserId'dir (REST-216/217 - ödemeyi/bahşişi TAHSİL EDEN) -
    /// REST-223'ün Order.CreatorId için işaret ettiği "garson kimliği" belirsizliğine BURADA
    /// KONU DEĞİL: bahşiş bir SİPARİŞE değil bir ÖDEMEYE bağlıdır, ve ödemeyi kimin aldığı zaten
    /// doğrudan izlenen bir alandır.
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
        /// Saat dilimi (0-23) bazında - bkz. Jira "vardiya/saat bazında dağılım". Bu sistemde ayrı
        /// bir Vardiya (Shift) kavramı MODELLENMEDİĞİNDEN (CashSession kişisel bir kasiyer oturumu,
        /// bir "vardiyayı" temsil etmez) saat dilimi bu eksenin YERİNE geçer - REST-226'daki AYNI
        /// tasarım kararı.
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
        /// <summary>bkz. Payment.ReceivedByUserId - null, REST-217 ÖNCESİ (kasiyeri bilinmeyen) geçmiş ödemeler için "Bilinmiyor" anlamına gelir, sahte bir kullanıcıya atanmaz.</summary>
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

    /// <summary>bkz. GetCashSessionReportInput (REST-220) İLE AYNI iş günü aralığı deseni.</summary>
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
