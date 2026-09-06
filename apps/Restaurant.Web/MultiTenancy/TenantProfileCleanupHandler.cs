using System.Threading.Tasks;
using Restaurant.Shared.Onboarding;
using Volo.Abp.DependencyInjection;
using Volo.Abp.Domain.Entities.Events;
using Volo.Abp.EventBus;
using Volo.Abp.TenantManagement;

namespace Restaurant.Web.MultiTenancy;

/// <summary>
/// Tenant silindikten sonra ilgili tenant'a ait profil verilerini temizlemek için kullanılan event handler.
/// KVKK gereksinimlerini karşılamak için tenant silindiğinde ilgili profil verilerinin temizlenmesi gerekir.
/// </summary>
[Restaurant.Shared.Sync.ReplayBehaviorAttribute(Restaurant.Shared.Sync.ReplayBehavior.Preserve)]
public class TenantProfileCleanupHandler : ILocalEventHandler<EntityDeletedEventData<Tenant>>, ITransientDependency
{
    private readonly TenantProfileManager _tenantProfileManager;

    public TenantProfileCleanupHandler(TenantProfileManager tenantProfileManager)
    {
        _tenantProfileManager = tenantProfileManager;
    }

    public async Task HandleEventAsync(EntityDeletedEventData<Tenant> eventData)
    {
        await _tenantProfileManager.DeleteForTenantAsync(eventData.Entity.Id);
    }
}
