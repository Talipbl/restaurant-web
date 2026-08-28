using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.Localization;
using Restaurant.Products.Entities;
using Restaurant.Shared.Features;
using Restaurant.Shared.Localization;
using Restaurant.Web.Permissions;
using Restaurant.Web.Services.Dtos;
using Volo.Abp;
using Volo.Abp.Domain.Repositories;
using Volo.Abp.Features;
using Volo.Abp.Identity;
using Volo.Abp.MultiTenancy;
using Volo.Abp.TenantManagement;

namespace Restaurant.Web.Services;

/// <summary>
/// Kiracı başına kota kullanımını (tenant quota usage) döner. Bu, host'un kiracılar için kota limitlerini ve mevcut kullanım durumunu izlemesine olanak tanır.
/// </summary>
[RemoteService(IsMetadataEnabled = false)]
[Authorize(WebPermissions.TenantQuotas.Default)]
public class TenantQuotaUsageAppService : WebAppService, ITenantQuotaUsageAppService
{
    private readonly ITenantRepository _tenantRepository;
    private readonly ICurrentTenant _currentTenant;
    private readonly IFeatureChecker _featureChecker;
    private readonly IOrganizationUnitRepository _organizationUnitRepository;
    private readonly IIdentityUserRepository _identityUserRepository;
    private readonly IRepository<Product, Guid> _productRepository;
    private readonly IStringLocalizer<SharedResource> _sharedLocalizer;

    public TenantQuotaUsageAppService(
        ITenantRepository tenantRepository,
        ICurrentTenant currentTenant,
        IFeatureChecker featureChecker,
        IOrganizationUnitRepository organizationUnitRepository,
        IIdentityUserRepository identityUserRepository,
        IRepository<Product, Guid> productRepository,
        IStringLocalizer<SharedResource> sharedLocalizer)
    {
        _tenantRepository = tenantRepository;
        _currentTenant = currentTenant;
        _featureChecker = featureChecker;
        _organizationUnitRepository = organizationUnitRepository;
        _identityUserRepository = identityUserRepository;
        _productRepository = productRepository;
        _sharedLocalizer = sharedLocalizer;
    }

    public async Task<List<TenantQuotaUsageDto>> GetListAsync()
    {
        var tenants = await _tenantRepository.GetListAsync();
        var result = new List<TenantQuotaUsageDto>();

        foreach (var tenant in tenants)
        {
            using (_currentTenant.Change(tenant.Id, tenant.Name))
            {
                result.Add(new TenantQuotaUsageDto
                {
                    TenantId = tenant.Id,
                    TenantName = tenant.Name,
                    Quotas = new List<QuotaUsageItemDto>
                    {
                        await BuildItemAsync(
                            QuotaFeatures.MaxOrganizationUnits,
                            "Feature:Quotas.MaxOrganizationUnits",
                            (int)await _organizationUnitRepository.GetCountAsync()),

                        await BuildItemAsync(
                            QuotaFeatures.MaxUsers,
                            "Feature:Quotas.MaxUsers",
                            (int)await _identityUserRepository.GetCountAsync()),

                        await BuildItemAsync(
                            QuotaFeatures.MaxProducts,
                            "Feature:Quotas.MaxProducts",
                            (int)await _productRepository.GetCountAsync())
                    }
                });
            }
        }

        return result;
    }

    private async Task<QuotaUsageItemDto> BuildItemAsync(string featureName, string displayNameKey, int currentCount)
    {
        return new QuotaUsageItemDto
        {
            FeatureName = featureName,
            DisplayName = _sharedLocalizer[displayNameKey].Value,
            CurrentCount = currentCount,
            Limit = await _featureChecker.GetAsync(featureName, QuotaFeatures.Unlimited)
        };
    }
}
