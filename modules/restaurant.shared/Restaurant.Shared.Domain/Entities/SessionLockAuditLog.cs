using System;
using Restaurant.Shared.Enums;
using Volo.Abp.Domain.Entities.Auditing;
using Volo.Abp.MultiTenancy;

namespace Restaurant.Shared.Entities
{
    /// <summary>
    /// bkz. REST-234 - kilitleme/açma/başarısız PIN denemesi olaylarının değişmez denetim kaydı.
    /// "Açık kimin vardiyasında çıktı" (REST-220 kasa mutabakatı) ve başarısız deneme kümelenmesi
    /// (güvenlik sinyali) sorularını cevaplamak için: kim, ne zaman, hangi şube, hangi terminal.
    ///
    /// Diğer entity'lerin aksine (BranchOperationState, UserPin, vb.) kullanıcı/şube başına TEK
    /// satır DEĞİL - her olay ayrı bir satır (append-only log), Id ilişkili bir kavrama bağlı değil.
    /// </summary>
    public class SessionLockAuditLog : CreationAuditedEntity<Guid>, IMultiTenant
    {
        public Guid? TenantId { get; private set; }

        public Guid UserId { get; private set; }

        public Guid? OrganizationUnitId { get; private set; }

        public SessionLockEventType EventType { get; private set; }

        /// <summary>
        /// bkz. REST-232 - proje şu an cihaz/terminal kaydı tutmuyor (bilinçli olarak kapsam dışı).
        /// IP adresi, ek altyapı gerektirmeden "hangi terminal" sorusuna en yakın yaklaşık cevaptır.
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
