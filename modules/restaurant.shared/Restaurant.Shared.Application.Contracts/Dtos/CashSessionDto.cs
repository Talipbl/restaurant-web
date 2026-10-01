using System;

namespace Restaurant.Shared.Dtos
{
    public class CashSessionDto
    {
        public Guid Id { get; set; }

        public Guid OrganizationUnitId { get; set; }

        public Guid CashierUserId { get; set; }

        public string? CashierUserName { get; set; }

        public int Status { get; set; }

        public decimal OpeningFloat { get; set; }

        public DateTime OpenedAt { get; set; }

        public Guid OpenedByUserId { get; set; }

        public string? OpenedByUserName { get; set; }

        public DateTime? ClosedAt { get; set; }

        public Guid? ClosedByUserId { get; set; }

        public string? ClosedByUserName { get; set; }

        public decimal? CountedCash { get; set; }

        public decimal? ExpectedCash { get; set; }

        public decimal? Difference { get; set; }

        /// <summary>Ödeme tipi bazında kırılım; yalnızca kapanışta/GetAsync'te dolu.</summary>
        public CashSessionPaymentBreakdownDto? PaymentBreakdown { get; set; }
    }

    public class CashSessionPaymentBreakdownDto
    {
        public decimal CashAmount { get; set; }

        public decimal CardAmount { get; set; }

        public decimal MealCardAmount { get; set; }

        public decimal OtherAmount { get; set; }

        /// <summary>Nakit ödemelerin bahşiş toplamı - ayrı gösterilir (bkz. Payment.Tip sınıf üstü açıklaması).</summary>
        public decimal CashTipTotal { get; set; }

        public decimal CashInMovementsTotal { get; set; }

        public decimal CashOutMovementsTotal { get; set; }

        /// <summary>Kapanış hesabında nakit bahşişin beklenen kasaya dahil edilip edilmediği.</summary>
        public bool TipsCountTowardCash { get; set; }
    }
}
