using System;

namespace Restaurant.Shared.Dtos
{
    /// <summary>bkz. REST-220 - kasa oturumu mutabakat satırı. Yalnızca KAPANMIŞ oturumlar için üretilir (bkz. GetSessionReportAsync).</summary>
    public class CashSessionReportItemDto
    {
        public Guid Id { get; set; }

        public Guid OrganizationUnitId { get; set; }

        public Guid CashierUserId { get; set; }

        /// <summary>Kullanıcı silinmişse/bulunamazsa null - "Bilinmiyor" olarak gösterilmeli.</summary>
        public string? CashierDisplayName { get; set; }

        public decimal OpeningFloat { get; set; }

        public DateTime OpenedAt { get; set; }

        public DateTime? ClosedAt { get; set; }

        public Guid? ClosedByUserId { get; set; }

        public decimal CountedCash { get; set; }

        public decimal ExpectedCash { get; set; }

        /// <summary>bkz. REST-220 kuralı - İŞARETLİ: eksi = açık, artı = fazla. Mutlak değer ALINMAZ.</summary>
        public decimal Difference { get; set; }

        public CashSessionPaymentBreakdownDto PaymentBreakdown { get; set; } = new();
    }
}
