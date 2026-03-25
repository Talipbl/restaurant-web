using Restaurant.Shared.Data;
using Restaurant.Shared.Samples.Dtos;
using Restaurant.Shared.Settings;
using System.Threading.Tasks;
using Volo.Abp.Authorization;
using Volo.Abp.SettingManagement;

namespace Restaurant.Shared.Samples
{
    public class OrganizationUnitContextAppService : AppService, IOrganizationUnitContextAppService
    {
        private readonly ISettingManager _settingManager;
        private readonly IOrganizationUnitScopeProvider _ouScopeProvider;
        private readonly ICurrentOrganizationUnit _currentOu;

        public OrganizationUnitContextAppService(
            ISettingManager settingManager,
            IOrganizationUnitScopeProvider ouScopeProvider,
            ICurrentOrganizationUnit currentOu)
        {
            _settingManager = settingManager;
            _ouScopeProvider = ouScopeProvider;
            _currentOu = currentOu;
        }

        public virtual async Task<OrganizationUnitContextDto> GetAsync()
        {
            await _ouScopeProvider.EnsureLoadedAsync();

            return new OrganizationUnitContextDto
            {
                CurrentOrganizationUnitId = _currentOu.Id,
                AccessibleOrganizationUnitIds = new(_ouScopeProvider.AccessibleOrganizationUnitIds)
            };
        }

        public virtual async Task SetCurrentOrganizationUnitAsync(SetCurrentOrganizationUnitDto input)
        {
            await _ouScopeProvider.EnsureLoadedAsync();

            if (!await _ouScopeProvider.IsAccessibleAsync(input.OrganizationUnitId))
            {
                throw new AbpAuthorizationException("OrganizationUnitId is not accessible for current user.");
            }

            // User-scoped setting
            await _settingManager.SetForCurrentUserAsync(
                SharedSettings.CurrentOrganizationUnitId,
                input.OrganizationUnitId.ToString()
            );

            // Aynı request içinde de hemen etkili olsun:
            _currentOu.Change(input.OrganizationUnitId);
        }

        public virtual async Task ClearCurrentOrganizationUnitAsync()
        {
            await _settingManager.SetForCurrentUserAsync(
                SharedSettings.CurrentOrganizationUnitId,
                null
            );

            _currentOu.Change(null);
        }
    }
}
