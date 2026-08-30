using System.Threading.Tasks;
using Restaurant.Shared.Onboarding;
using Volo.Abp.Data;
using Volo.Abp.DependencyInjection;
using Volo.Abp.MultiTenancy;
using Volo.Abp.TenantManagement;

namespace Restaurant.Web.MultiTenancy;

/// <summary>
/// bkz. REST-270 - <see cref="IOnboardingTenantInfoProvider"/>'ın gerçek uygulaması.
///
/// <c>Tenant.DisplayName</c> AbpTenants tablosunda yaşıyor ve yalnızca host tarafından
/// okunabiliyor; kiracının kendi oturumunda bile bu sorgu <see cref="ICurrentTenant.Change"/>
/// ile host bağlamına geçmeyi gerektirmiyor çünkü Tenant entity'si IMultiTenant DEĞİL.
/// </summary>
[Dependency(ReplaceServices = true)]
public class OnboardingTenantInfoProvider : IOnboardingTenantInfoProvider, ITransientDependency
{
    private readonly ITenantRepository _tenantRepository;
    private readonly ICurrentTenant _currentTenant;

    public OnboardingTenantInfoProvider(
        ITenantRepository tenantRepository,
        ICurrentTenant currentTenant)
    {
        _tenantRepository = tenantRepository;
        _currentTenant = currentTenant;
    }

    public async Task<string?> GetDisplayNameAsync()
    {
        if (_currentTenant.Id == null)
        {
            return null;
        }

        var tenant = await _tenantRepository.FindAsync(_currentTenant.Id.Value);
        if (tenant == null)
        {
            return null;
        }

        var displayName = tenant.GetProperty<string>("DisplayName");

        return displayName.IsNullOrWhiteSpace() ? tenant.Name : displayName;
    }
}
