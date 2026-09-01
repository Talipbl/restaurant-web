using System;
using Restaurant.Shared.Enums;
using Volo.Abp.Domain.Entities.Auditing;
using Volo.Abp.MultiTenancy;

namespace Restaurant.Shared.Entities
{
    /// <summary>
    /// Oturum kilitleme ve açma olaylarını kaydeden denetim günlüğü varlığıdır. Bu varlık, kullanıcıların oturumlarını kilitlediği veya açtığı durumları izlemek için kullanılır. Her bir olay, ilgili kullanıcı, organizasyon birimi ve olay türü ile birlikte kaydedilir. Ayrıca, olayın gerçekleştiği IP adresi de tutulur.
    /// </summary>
    public class SessionLockAuditLog : CreationAuditedEntity<Guid>, IMultiTenant
    {
        public Guid? TenantId { get; private set; }

        public Guid UserId { get; private set; }

        public Guid? OrganizationUnitId { get; private set; }

        public SessionLockEventType EventType { get; private set; }

        /// <summary>
        /// Olayın gerçekleştiği IP adresini temsil eder. Bu özellik, oturum kilitleme veya açma olaylarının hangi IP adresinden gerçekleştirildiğini izlemek için kullanılır. IP adresi, kullanıcıların güvenlik ve izlenebilirlik açısından önemli bir bilgidir.
        /// </summary>
        public string? IpAddress { get; private set; }

        protected SessionLockAuditLog()
        {
        }

        public SessionLockAuditLog(
            Guid id,
            Guid userId,
            Guid? organizationUnitId,
            SessionLockEventType eventType,
            string? ipAddress) : base(id)
        {
            UserId = userId;
            OrganizationUnitId = organizationUnitId;
            EventType = eventType;
            IpAddress = ipAddress;
        }
    }
}
