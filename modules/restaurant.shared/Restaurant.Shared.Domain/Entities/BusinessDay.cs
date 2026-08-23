using Restaurant.Shared.Enums;
using Restaurant.Shared.Organizations;
using System;
using Volo.Abp;
using Volo.Abp.Domain.Entities.Auditing;
using Volo.Abp.MultiTenancy;

namespace Restaurant.Shared.Entities
{
    /// <summary>
    /// bkz. REST-215 - bir şubenin bir takvim tarihi için iş günü kaydı. Her açılış yeni bir satır
    /// oluşturur (BranchOperationState'in aksine 1-1 DEĞİL, şube başına tarihsel bir geçmiş
    /// birikir) - "gün açma/kapama kim tarafından ne zaman yapıldı" denetimi bu satırların kendisi
    /// üzerinden sağlanır, ayrı bir audit log'a gerek yoktur. Bir şube için en fazla BİR satır
    /// Status=Open olabilir (bkz. BusinessDayManager.OpenDayAsync - önceki gün kapatılmadan yenisi
    /// açılamaz kuralı bunu sağlar; DB tarafında da filtreli benzersiz indeksle korunur).
    /// </summary>
    public class BusinessDay : FullAuditedAggregateRoot<Guid>, IMultiTenant, IMultiOrganizationUnit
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
