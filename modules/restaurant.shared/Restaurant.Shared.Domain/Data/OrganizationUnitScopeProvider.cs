using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.DependencyInjection;
using Volo.Abp.DependencyInjection;

namespace Restaurant.Shared.Data
{
    public class OrganizationUnitScopeProvider : IOrganizationUnitScopeProvider, ISingletonDependency
    {
        private static readonly AsyncLocal<List<Guid>?> AccessibleOuIdsLocal = new();
        private static readonly AsyncLocal<bool> IsLoadedLocal = new();

        private readonly IServiceScopeFactory _serviceScopeFactory;

        public IReadOnlyList<Guid> AccessibleOrganizationUnitIds => AccessibleOuIdsLocal.Value ?? new List<Guid>();

        public bool IsLoaded => IsLoadedLocal.Value;

        public OrganizationUnitScopeProvider(IServiceScopeFactory serviceScopeFactory)
        {
            _serviceScopeFactory = serviceScopeFactory;
        }

        public async Task<IReadOnlyList<Guid>> FetchAccessibleOrganizationUnitIdsAsync()
        {
            using var scope = _serviceScopeFactory.CreateScope();
            var accessor = scope.ServiceProvider.GetRequiredService<CurrentOrganizationUnitAccessor>();

            return (await accessor.GetAccessibleOrganizationUnitIdsAsync()).Distinct().ToList();
        }

        public void CommitAccessibleOrganizationUnitIds(IReadOnlyList<Guid> ids)
        {
            AccessibleOuIdsLocal.Value = ids.ToList();
            IsLoadedLocal.Value = true;
        }

        public async Task<bool> IsAccessibleAsync(Guid organizationUnitId)
        {
            // Ambient state'e (IsLoaded/AccessibleOrganizationUnitIds) güvenmek yerine burada
            // her zaman taze bir kontrol yapılıyor - zira bu metodun kendisi async olduğundan,
            // EnsureLoadedAsync'in yaptığı commit, BU metodun çağıranına yansımayabilir; bu yüzden
            // doğruluk, ambient okumaya değil, doğrudan fetch edilen sonuca dayandırılıyor.
            if (IsLoaded)
            {
                return AccessibleOrganizationUnitIds.Contains(organizationUnitId);
            }

            var ids = await FetchAccessibleOrganizationUnitIdsAsync();
            CommitAccessibleOrganizationUnitIds(ids);
            return ids.Contains(organizationUnitId);
        }
    }
}
