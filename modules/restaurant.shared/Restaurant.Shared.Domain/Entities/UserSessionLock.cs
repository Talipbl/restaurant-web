using System;
using Volo.Abp.Domain.Entities.Auditing;
using Volo.Abp.MultiTenancy;

namespace Restaurant.Shared.Entities
{
    /// <summary>
    /// bkz. REST-231 - kullanıcının oturumunun (aynı cihazda) kilitli olup olmadığı. PIN altyapısı
    /// (REST-230, <see cref="UserPin"/>) İLE AYNI kimliklendirici deseni: Id, kullanıcının Guid'i
    /// ile AYNIDIR - kullanıcı başına en fazla bir satır olabilir.
    ///
    /// Bu satırın varlığı ABP Dynamic Claims tarafından HER İSTEKTE okunur (bkz.
    /// SessionLockDynamicClaimsContributor) - kilit, cookie/token'a gömülü statik bir claim DEĞİL,
    /// sunucu tarafında anlık olarak sorgulanan bir state'tir.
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
