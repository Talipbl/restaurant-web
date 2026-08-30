using System.Threading.Tasks;
using Restaurant.Shared.Onboarding;
using Volo.Abp.DependencyInjection;
using Volo.Abp.Domain.Entities.Events;
using Volo.Abp.EventBus;
using Volo.Abp.TenantManagement;

namespace Restaurant.Web.MultiTenancy;

/// <summary>
/// bkz. REST-271 - bir kiracı silindiğinde işletme profili de silinir.
///
/// TenantDomainCleanupHandler İLE AYNI desen, ama burada ek bir gerekçe var: profil yetkili
/// kişinin adını, telefonunu ve e-postasını tutuyor - yani kişisel veri. Kiracı silindikten
/// sonra bu kaydın ortada kalması KVKK açısından kabul edilemez.
/// </summary>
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
