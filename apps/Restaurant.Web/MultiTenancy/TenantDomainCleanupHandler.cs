using System.Threading.Tasks;
using Restaurant.Shared.MultiTenancy;
using Volo.Abp.Domain.Entities.Events;
using Volo.Abp.DependencyInjection;
using Volo.Abp.EventBus;
using Volo.Abp.TenantManagement;

namespace Restaurant.Web.MultiTenancy;

/// <summary>Bir kiracı silindiğinde ona bağlı özel alan adı kayıtları da temizlenir.</summary>
[Restaurant.Shared.Sync.ReplayBehaviorAttribute(Restaurant.Shared.Sync.ReplayBehavior.Preserve)]
public class TenantDomainCleanupHandler : ILocalEventHandler<EntityDeletedEventData<Tenant>>, ITransientDependency
{
    private readonly TenantDomainManager _tenantDomainManager;

    public TenantDomainCleanupHandler(TenantDomainManager tenantDomainManager)
    {
        _tenantDomainManager = tenantDomainManager;
    }

    public async Task HandleEventAsync(EntityDeletedEventData<Tenant> eventData)
    {
        await _tenantDomainManager.DeleteAllForTenantAsync(eventData.Entity.Id);
    }
}
