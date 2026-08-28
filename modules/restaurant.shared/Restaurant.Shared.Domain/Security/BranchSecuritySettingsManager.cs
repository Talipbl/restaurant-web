using System;
using System.Threading.Tasks;
using Restaurant.Shared.Entities;
using Volo.Abp.Domain.Repositories;
using Volo.Abp.Domain.Services;

namespace Restaurant.Shared.Security
{
    /// <summary>bkz. REST-232 - BranchSecuritySettings'in tek yazma/okuma yolu (BusinessDayManager'ın gün başlangıç saati kısmıyla AYNI desen).</summary>
    public class BranchSecuritySettingsManager : DomainService
    {
        private readonly IRepository<BranchSecuritySettings, Guid> _repository;

        public BranchSecuritySettingsManager(IRepository<BranchSecuritySettings, Guid> repository)
        {
            _repository = repository;
        }

        public virtual async Task<int> GetInactivityLockTimeoutMinutesAsync(Guid organizationUnitId)
        {
            var settings = await _repository.FindAsync(organizationUnitId);
            return settings?.InactivityLockTimeoutMinutes ?? BranchSecuritySettings.DefaultInactivityLockTimeoutMinutes;
        }

        public virtual async Task<BranchSecuritySettings> UpdateInactivityLockTimeoutMinutesAsync(Guid organizationUnitId, int minutes)
        {
            var settings = await _repository.FindAsync(organizationUnitId);

            if (settings == null)
            {
                settings = new BranchSecuritySettings(organizationUnitId, minutes);
                await _repository.InsertAsync(settings, autoSave: true);
                return settings;
            }

            settings.SetInactivityLockTimeoutMinutes(minutes);
            await _repository.UpdateAsync(settings, autoSave: true);
            return settings;
        }
    }
}
