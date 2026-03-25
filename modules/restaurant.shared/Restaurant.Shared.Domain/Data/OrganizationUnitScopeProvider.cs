using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Volo.Abp.DependencyInjection;

namespace Restaurant.Shared.Data
{
    public class OrganizationUnitScopeProvider : IOrganizationUnitScopeProvider, IScopedDependency
    {
        private readonly CurrentOrganizationUnitAccessor _accessor;

        private List<Guid> _accessibleOuIds = new();
        public IReadOnlyList<Guid> AccessibleOrganizationUnitIds => _accessibleOuIds;

        public bool IsLoaded { get; private set; }

        public OrganizationUnitScopeProvider(CurrentOrganizationUnitAccessor accessor)
        {
            _accessor = accessor;
        }

        public async Task EnsureLoadedAsync()
        {
            if (IsLoaded)
            {
                return;
            }

            _accessibleOuIds = (await _accessor.GetAccessibleOrganizationUnitIdsAsync()).Distinct().ToList();
            IsLoaded = true;
        }

        public async Task<bool> IsAccessibleAsync(Guid organizationUnitId)
        {
            await EnsureLoadedAsync();
            return _accessibleOuIds.Contains(organizationUnitId);
        }
    }
}
