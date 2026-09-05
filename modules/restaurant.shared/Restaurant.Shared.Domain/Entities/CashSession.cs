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
    }
}
