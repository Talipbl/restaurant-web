using System;
using Volo.Abp;
using Volo.Abp.Domain.Entities.Auditing;
using Volo.Abp.MultiTenancy;

namespace Restaurant.Shared.Entities
{
    /// <summary>Şube bazlı güvenlik ayarlarını temsil eden varlık. Bu ayarlar, her şube için ayrı ayrı yapılandırılabilir ve şubenin güvenlik politikalarını belirler.
    /// </summary>
    public class BranchSecuritySettings : FullAuditedAggregateRoot<Guid>, IMultiTenant
    {
        public const int DefaultInactivityLockTimeoutMinutes = 5;
        public const int MinInactivityLockTimeoutMinutes = 1;
        public const int MaxInactivityLockTimeoutMinutes = 120;

        public Guid? TenantId { get; private set; }

        /// <summary>Id'nin takma adı - okunabilirlik için. Ayrı bir sütun değildir.</summary>
        public Guid OrganizationUnitId => Id;

        /// <summary>Hareketsizlik sonrası oturumun otomatik kilitleneceği süre (dakika).</summary>
        public int InactivityLockTimeoutMinutes { get; private set; }

        protected BranchSecuritySettings()
        {
        }

        public BranchSecuritySettings(Guid organizationUnitId, int inactivityLockTimeoutMinutes) : base(organizationUnitId)
        {
            SetInactivityLockTimeoutMinutes(inactivityLockTimeoutMinutes);
        }

        public void SetInactivityLockTimeoutMinutes(int minutes)
        {
            if (minutes < MinInactivityLockTimeoutMinutes || minutes > MaxInactivityLockTimeoutMinutes)
            {
                throw new BusinessException(SharedErrorCodes.InvalidInactivityLockTimeoutMinutes)
                    .WithData("InactivityLockTimeoutMinutes", minutes)
                    .WithData("Min", MinInactivityLockTimeoutMinutes)
                    .WithData("Max", MaxInactivityLockTimeoutMinutes);
            }

            InactivityLockTimeoutMinutes = minutes;
        }
    }
}
