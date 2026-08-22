using Microsoft.AspNetCore.Authorization;
using Restaurant.Shared.Dtos;
using Restaurant.Shared.Permissions;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Volo.Abp.Domain.Repositories;
using Volo.Abp.Identity;

namespace Restaurant.Shared.Organizations
{
    /// <summary>bkz. REST-208 - IBranchOperationAppService implementasyonu, salt görünürlük.</summary>
    public class BranchOperationAppService : AppService, IBranchOperationAppService
    {
        private readonly BranchOperationStateManager _branchOperationStateManager;
        private readonly IOrganizationUnitRepository _organizationUnitRepository;

        public BranchOperationAppService(
            BranchOperationStateManager branchOperationStateManager,
            IOrganizationUnitRepository organizationUnitRepository)
        {
            _branchOperationStateManager = branchOperationStateManager;
            _organizationUnitRepository = organizationUnitRepository;
        }

        [Authorize(Policy = SharedPermissions.OrganizationUnits.ViewAll)]
        public async Task<List<FrozenBranchWarningDto>> GetFrozenBranchesAsync()
        {
            var frozenBranches = await _branchOperationStateManager.GetFrozenBranchesAsync();

            if (frozenBranches.Count == 0)
            {
                return new List<FrozenBranchWarningDto>();
            }

            var organizationUnitIds = frozenBranches.Select(x => x.OrganizationUnitId).ToList();
            var organizationUnits = (await _organizationUnitRepository.GetListAsync())
                .Where(ou => organizationUnitIds.Contains(ou.Id))
                .ToDictionary(ou => ou.Id);

            return frozenBranches.Select(state => new FrozenBranchWarningDto
            {
                OrganizationUnitId = state.OrganizationUnitId,
                OrganizationUnitDisplayName = organizationUnits.TryGetValue(state.OrganizationUnitId, out var ou)
                    ? ou.DisplayName
                    : string.Empty,
                FrozenReason = (int)state.FrozenReason!.Value,
                FrozenAt = state.FrozenAt,
                HoursFrozen = state.FrozenAt.HasValue
                    ? Math.Round((Clock.Now - state.FrozenAt.Value).TotalHours, 1)
                    : 0,
                FrozenReferenceId = state.FrozenReferenceId
            }).ToList();
        }
    }
}
