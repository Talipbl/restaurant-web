using System.Threading.Tasks;
using Microsoft.AspNetCore.Authorization;
using Restaurant.Shared.Data;
using Restaurant.Shared.Dtos;
using Restaurant.Shared.Organizations;
using Restaurant.Shared.Permissions;

namespace Restaurant.Shared.Security
{
    /// <summary>bkz. REST-232 - IBranchSecuritySettingsAppService implementasyonu.</summary>
    public class BranchSecuritySettingsAppService : AppService, IBranchSecuritySettingsAppService
    {
        private readonly BranchSecuritySettingsManager _branchSecuritySettingsManager;
        private readonly ICurrentOrganizationUnit _currentOu;

        public BranchSecuritySettingsAppService(
            BranchSecuritySettingsManager branchSecuritySettingsManager,
            ICurrentOrganizationUnit currentOu)
        {
            _branchSecuritySettingsManager = branchSecuritySettingsManager;
            _currentOu = currentOu;
        }

        public async Task<BranchSecuritySettingsDto> GetSettingsAsync()
        {
            var organizationUnitId = OrganizationUnitContextGuard.GetRequiredCurrentOrganizationUnitId(_currentOu);
            var minutes = await _branchSecuritySettingsManager.GetInactivityLockTimeoutMinutesAsync(organizationUnitId);

            return new BranchSecuritySettingsDto
            {
                OrganizationUnitId = organizationUnitId,
                InactivityLockTimeoutMinutes = minutes
            };
        }

        [Authorize(Policy = SharedPermissions.SessionLock.ManageSettings)]
        public async Task<BranchSecuritySettingsDto> UpdateSettingsAsync(UpdateBranchSecuritySettingsDto input)
        {
            var organizationUnitId = OrganizationUnitContextGuard.GetRequiredCurrentOrganizationUnitId(_currentOu);
            var settings = await _branchSecuritySettingsManager.UpdateInactivityLockTimeoutMinutesAsync(
                organizationUnitId, input.InactivityLockTimeoutMinutes);

            return new BranchSecuritySettingsDto
            {
                OrganizationUnitId = settings.OrganizationUnitId,
                InactivityLockTimeoutMinutes = settings.InactivityLockTimeoutMinutes
            };
        }
    }
}
