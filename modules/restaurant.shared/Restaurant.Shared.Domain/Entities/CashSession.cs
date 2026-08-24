using Restaurant.Shared.Enums;
using Restaurant.Shared.Organizations;
using System;
using Volo.Abp;
using Volo.Abp.Domain.Entities.Auditing;
using Volo.Abp.MultiTenancy;

namespace Restaurant.Shared.Entities
{
    /// <summary>
    /// bkz. REST-216 - bir kasiyerin vardiya bazlı kasa oturumu. BusinessDay (REST-215) ile AYNI
    /// desende (her açılış yeni bir satır - tarihsel geçmiş birikir), ama benzersizlik şube başına
    /// DEĞİL, KASİYER başına: aynı şubede birden fazla kasiyer aynı anda açık oturuma sahip
    /// olabilir (bkz. BusinessDayManager.OpenDayAsync ile KARŞILAŞTIR - orada şube başına tekil).
    /// Beklenen nakit (ExpectedCash) ve fark (Difference), kapanış anında AppService katmanında
    /// (Order modülünden nakit satış toplamı sorularak - cross-module, bkz.
    /// CashSessionAppService.CloseAsync) hesaplanıp bu entity'ye geçirilir; entity kendisi
    /// hesaplama YAPMAZ, yalnızca yapısal geçişi (Open→Closed) doğrular.
    /// </summary>
    public class CashSession : FullAuditedAggregateRoot<Guid>, IMultiTenant, IMultiOrganizationUnit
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
