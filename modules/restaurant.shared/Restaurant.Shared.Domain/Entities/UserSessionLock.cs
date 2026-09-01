using System;
using Volo.Abp.Domain.Entities.Auditing;
using Volo.Abp.MultiTenancy;

namespace Restaurant.Shared.Entities
{
    /// <summary>
    /// Kullanıcının oturum kilitleme durumunu temsil eden bir varlık. Bu, kullanıcıların oturumlarını kilitlemek veya kilidini açmak için kullanılabilir.
    /// </summary>
    public class UserSessionLock : FullAuditedAggregateRoot<Guid>, IMultiTenant
    {
        public Guid? TenantId { get; private set; }

        /// <summary>Id'nin takma adı - okunabilirlik için. Ayrı bir sütun değildir.</summary>
        public Guid UserId => Id;

        public bool IsLocked { get; private set; }

        public DateTime? LockedAt { get; private set; }

        protected UserSessionLock()
        {
        }

        public UserSessionLock(Guid userId) : base(userId)
        {
        }

        public void Lock(DateTime lockedAt)
        {
            IsLocked = true;
            LockedAt = lockedAt;
        }

        public void Unlock()
        {
            IsLocked = false;
            LockedAt = null;
        }
    }
}
