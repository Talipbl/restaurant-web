using Restaurant.Shared.Organizations;
using System;
using Volo.Abp.Domain.Entities.Auditing;
using Volo.Abp.MultiTenancy;

namespace Restaurant.Inventory.Entities
{
    /// <summary>
    /// OrderCompletedEto/OrderCancelledEto handler'larının aynı event'i iki kez işlememesi için
    /// tutulan kayıt (bkz. REST-103/132). (OrderId, EventType) üzerinde unique index bu garantiyi
    /// veritabanı seviyesinde sağlıyor - handler insert'ten önce kontrol eder, insert unique
    /// constraint'e çarparsa da event zaten işlenmiş demektir.
    /// </summary>
    public class ProcessedOrderEvent : CreationAuditedAggregateRoot<Guid>, IMultiTenant, IMultiOrganizationUnit
    {
        public Guid OrderId { get; private set; }

        public ProcessedOrderEventType EventType { get; private set; }

        public Guid? TenantId { get; set; }

        public Guid OrganizationUnitId { get; set; }

        protected ProcessedOrderEvent() { }

        public ProcessedOrderEvent(Guid id, Guid orderId, ProcessedOrderEventType eventType, Guid organizationUnitId)
            : base(id)
        {
            OrderId = orderId;
            EventType = eventType;
            OrganizationUnitId = organizationUnitId;
        }
    }
}
