using Restaurant.Shared.Onboarding;
using Volo.Abp.Data;
using Volo.Abp.DependencyInjection;
using Volo.Abp.MultiTenancy;
using Volo.Abp.TenantManagement;

namespace Restaurant.Web.MultiTenancy;

/// <summary>
/// Onboarding aşamasında tenant bilgilerini sağlayan sınıf.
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
