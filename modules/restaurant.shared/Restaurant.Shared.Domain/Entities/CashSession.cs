using Restaurant.Shared.Authority;
using Restaurant.Shared.Enums;
using Restaurant.Shared.Organizations;
using System;
using Volo.Abp;
using Volo.Abp.MultiTenancy;

namespace Restaurant.Shared.Entities
{
    /// <summary>
    /// Kasiyerin açtığı ve kapattığı nakit oturumunu temsil eder. Açılışta kasada fiilen bulunan nakit miktarı (OpeningFloat) kaydedilir. Kapanışta kasada fiilen sayılan nakit (CountedCash) ile beklenen nakit (ExpectedCash) karşılaştırılır ve fark (Difference) hesaplanır. Bu fark, kasa açığı veya fazlasını gösterir.
    ///
    /// bkz. REST-295 - kasa oturumu ŞUBE-YAZARLI bir aggregate'tir. Oturumu açan otorite dışında
    /// kimse ona yazamaz: kutuda açılmış bir oturumu buluttan kapatmak, kasa farkının (Difference)
    /// iki farklı ExpectedCash hesabıyla iki kez yazılması demek olurdu.
    /// </summary>
    public class CashSession : BranchOwnedAggregateRoot<Guid>, IMultiTenant, IMultiOrganizationUnit
    {
        public Guid? TenantId { get; private set; }

        public Guid OrganizationUnitId { get; set; }

        public Guid CashierUserId { get; private set; }

        public CashSessionStatus Status { get; private set; }

        /// <summary>
        /// Kasiyer, oturum açarken kasada fiilen bulunan nakit miktarını girer (açılış fişi). Bu değer, kapanışta beklenen nakit hesabının başlangıç noktasıdır.
        /// </summary>
        public decimal OpeningFloat { get; private set; }

        public DateTime OpenedAt { get; private set; }

        public Guid OpenedByUserId { get; private set; }

        public DateTime? ClosedAt { get; private set; }

        public Guid? ClosedByUserId { get; private set; }

        /// <summary>Kapanışta fiilen sayılan nakit.</summary>
        public decimal? CountedCash { get; private set; }

        /// <summary>bkz. sınıf üstü açıklama - kapanış anında AppService'ten geçirilir.</summary>
        public decimal? ExpectedCash { get; private set; }

        /// <summary>CountedCash - ExpectedCash (kasa açığı negatif, fazlası pozitif).</summary>
        public decimal? Difference { get; private set; }

        /// <summary>
        /// Kapanış anındaki ödeme ve hareket toplamları. Bu alanlar sonradan değişebilen ödeme
        /// kayıtlarından yeniden hesaplanmaz; kutu ile bulut replay sonucunun aynı girdilerle
        /// doğrulanabilmesini sağlayan değişmez kapanış fotoğrafıdır.
        /// </summary>
        public decimal? ClosingCashAmount { get; private set; }
        public decimal? ClosingCardAmount { get; private set; }
        public decimal? ClosingMealCardAmount { get; private set; }
        public decimal? ClosingOtherAmount { get; private set; }
        public decimal? ClosingCashTipTotal { get; private set; }
        public decimal? ClosingCashInMovementsTotal { get; private set; }
        public decimal? ClosingCashOutMovementsTotal { get; private set; }
        public bool? ClosingTipsCountTowardCash { get; private set; }

        /// <summary>Sahiplik ancak oturum kapatıldıktan sonra buluta bırakılabilir.</summary>
        protected override bool IsOwnershipReleasable => Status == CashSessionStatus.Closed;

        protected CashSession()
        {
        }

        public CashSession(
            Guid id,
            Guid organizationUnitId,
            Guid cashierUserId,
            decimal openingFloat,
            DateTime openedAt,
            Guid openedByUserId
        ) : base(id)
        {
            OrganizationUnitId = organizationUnitId;
            CashierUserId = cashierUserId;
            OpeningFloat = openingFloat;
            OpenedAt = openedAt;
            OpenedByUserId = openedByUserId;
            Status = CashSessionStatus.Open;
        }

        public void Close(decimal countedCash, decimal expectedCash, DateTime closedAt, Guid closedByUserId)
        {
            if (Status != CashSessionStatus.Open)
            {
                throw new BusinessException(SharedErrorCodes.CashSessionAlreadyClosed)
                    .WithData("CashSessionId", Id);
            }

            Status = CashSessionStatus.Closed;
            CountedCash = countedCash;
            ExpectedCash = expectedCash;
            Difference = countedCash - expectedCash;
            ClosedAt = closedAt;
            ClosedByUserId = closedByUserId;
        }

        public void Close(
            decimal countedCash,
            CashSessionClosingCalculation calculation,
            DateTime closedAt,
            Guid closedByUserId)
        {
            Close(countedCash, calculation.CalculateExpectedCash(OpeningFloat), closedAt, closedByUserId);

            ClosingCashAmount = calculation.CashAmount;
            ClosingCardAmount = calculation.CardAmount;
            ClosingMealCardAmount = calculation.MealCardAmount;
            ClosingOtherAmount = calculation.OtherAmount;
            ClosingCashTipTotal = calculation.CashTipTotal;
            ClosingCashInMovementsTotal = calculation.CashInMovementsTotal;
            ClosingCashOutMovementsTotal = calculation.CashOutMovementsTotal;
            ClosingTipsCountTowardCash = calculation.TipsCountTowardCash;
        }

        public CashSessionClosingCalculation? GetClosingCalculation()
        {
            if (!ClosingCashAmount.HasValue || !ClosingCardAmount.HasValue ||
                !ClosingMealCardAmount.HasValue || !ClosingOtherAmount.HasValue ||
                !ClosingCashTipTotal.HasValue || !ClosingCashInMovementsTotal.HasValue ||
                !ClosingCashOutMovementsTotal.HasValue || !ClosingTipsCountTowardCash.HasValue)
            {
                return null;
            }

            return new CashSessionClosingCalculation(
                ClosingCashAmount.Value,
                ClosingCardAmount.Value,
                ClosingMealCardAmount.Value,
                ClosingOtherAmount.Value,
                ClosingCashTipTotal.Value,
                ClosingCashInMovementsTotal.Value,
                ClosingCashOutMovementsTotal.Value,
                ClosingTipsCountTowardCash.Value);
        }
    }

    public sealed record CashSessionClosingCalculation(
        decimal CashAmount,
        decimal CardAmount,
        decimal MealCardAmount,
        decimal OtherAmount,
        decimal CashTipTotal,
        decimal CashInMovementsTotal,
        decimal CashOutMovementsTotal,
        bool TipsCountTowardCash)
    {
        public decimal CalculateExpectedCash(decimal openingFloat)
        {
            return openingFloat
                + CashAmount
                + (TipsCountTowardCash ? CashTipTotal : 0m)
                + CashInMovementsTotal
                - CashOutMovementsTotal;
        }
    }
}
