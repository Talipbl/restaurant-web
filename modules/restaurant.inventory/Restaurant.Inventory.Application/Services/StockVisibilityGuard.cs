using Restaurant.Inventory.Permissions;
using Restaurant.Shared.Organizations;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Volo.Abp.Authorization.Permissions;
using Volo.Abp.DependencyInjection;

namespace Restaurant.Inventory.Services
{
    /// <summary>
    /// bkz. IStockVisibilityGuard. Sınıf adı arayüz adıyla ("I" hariç) tam eşleştiğinden ABP'nin
    /// conventional registration'ı bunu otomatik kaydeder (bkz. REST-210'da öğrenilen kısıt -
    /// SharedDomainModule'deki gibi ekstra bir AddTransient KAYDINA gerek yok).
    /// </summary>
    public class StockVisibilityGuard : IStockVisibilityGuard
    {
        private readonly IPermissionChecker _permissionChecker;
        private readonly BranchOperationStateManager _branchOperationStateManager;

        public StockVisibilityGuard(
            IPermissionChecker permissionChecker,
            BranchOperationStateManager branchOperationStateManager)
        {
            _permissionChecker = permissionChecker;
            _branchOperationStateManager = branchOperationStateManager;
        }

        public virtual async Task<HashSet<Guid>> GetHiddenOrganizationUnitIdsAsync(IEnumerable<Guid> organizationUnitIds)
        {
            var idSet = organizationUnitIds.ToHashSet();
            if (idSet.Count == 0)
            {
                return idSet;
            }

            if (await _permissionChecker.IsGrantedAsync(InventoryPermissions.StockCounts.ViewSystemStock))
            {
                idSet.Clear();
                return idSet;
            }

            var frozenOrganizationUnitIds = (await _branchOperationStateManager.GetFrozenBranchesAsync())
                .Select(state => state.OrganizationUnitId)
                .ToHashSet();

            idSet.IntersectWith(frozenOrganizationUnitIds);
            return idSet;
        }
    }
}
