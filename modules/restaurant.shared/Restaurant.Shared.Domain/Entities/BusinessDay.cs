using Restaurant.Shared.Authority;
using Restaurant.Shared.Enums;
using Restaurant.Shared.Organizations;
using System;
using Volo.Abp;
using Volo.Abp.MultiTenancy;

namespace Restaurant.Shared.Entities
{
    /// <summary>
    /// Bir şubenin bir takvim tarihi için iş günü kaydı. Her açılış yeni satır oluşturur (şube başına
    /// tarihsel geçmiş); "kim ne zaman açtı/kapadı" denetimi bu satırlardan okunur. Şubede en fazla
    /// BİR satır Status=Open olabilir (BusinessDayManager.OpenDayAsync ve filtreli benzersiz indeks).
    ///
    /// İş günü ŞUBE-YAZARLI bir aggregate'tir: kutuda açılan gün şubenin sahipliğine geçer ve bulut ona
    /// yazamaz; bulutta açılan gün yalnız buluttan kapatılır. İki otoritenin aynı günü kapatabilmesi
    /// gün sonu raporunu iki kez ürettirirdi.
    /// </summary>
    public class BusinessDay : BranchOwnedAggregateRoot<Guid>, IMultiTenant, IMultiOrganizationUnit
    {
        public Guid? TenantId { get; private set; }

        public Guid OrganizationUnitId { get; set; }

        /// <summary>
        /// Takvim günü DEĞİL, BranchDaySettings.DayStartHour'a göre hesaplanan iş günü tarihi (bkz.
        /// BusinessDayManager - ör. gün başlangıcı 06:00 iken 01:30'daki açılış bir önceki takvim
        /// gününe ait olur).
        /// </summary>
        public DateOnly BusinessDate { get; private set; }

        public BusinessDayStatus Status { get; private set; }

        public DateTime OpenedAt { get; private set; }

        public Guid OpenedByUserId { get; private set; }

        public DateTime? ClosedAt { get; private set; }

        public Guid? ClosedByUserId { get; private set; }

        /// <summary>Sahiplik ancak gün kapatıldıktan sonra buluta bırakılabilir.</summary>
        protected override bool IsOwnershipReleasable => Status == BusinessDayStatus.Closed;

        protected BusinessDay()
        {
        }

        public BusinessDay(
            Guid id,
            Guid organizationUnitId,
            DateOnly businessDate,
            DateTime openedAt,
            Guid openedByUserId
        ) : base(id)
        {
            OrganizationUnitId = organizationUnitId;
            BusinessDate = businessDate;
            OpenedAt = openedAt;
            OpenedByUserId = openedByUserId;
            Status = BusinessDayStatus.Open;
        }

        public void Close(DateTime closedAt, Guid closedByUserId)
        {
            if (Status != BusinessDayStatus.Open)
            {
                throw new BusinessException(SharedErrorCodes.BusinessDayAlreadyClosed)
                    .WithData("OrganizationUnitId", OrganizationUnitId)
                    .WithData("BusinessDate", BusinessDate);
            }

            Status = BusinessDayStatus.Closed;
            ClosedAt = closedAt;
            ClosedByUserId = closedByUserId;
        }
    }
}
