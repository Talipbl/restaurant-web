using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.Localization;
using Restaurant.Inventory.Features;
using Restaurant.Order.Features;
using Restaurant.Recipes.Features;
using Restaurant.Web.Permissions;
using Restaurant.Web.Services.Dtos;
using Volo.Abp;
using Volo.Abp.Features;
using Volo.Abp.MultiTenancy;
using Volo.Abp.TenantManagement;

namespace Restaurant.Web.Services;

/// <summary>
/// bkz. IHostModuleAdoptionAppService sınıf üstü açıklaması.
///
/// TenantQuotaUsageAppService İLE BİREBİR AYNI desen - oradaki [RemoteService(IsMetadataEnabled=false)]
/// ve "el ile controller yazma" açıklamaları buraya da aynen geçerlidir.
/// </summary>
[RemoteService(IsMetadataEnabled = false)]
[Authorize(WebPermissions.TenantQuotas.Default)]
public class HostModuleAdoptionAppService : WebAppService, IHostModuleAdoptionAppService
{
    /// <summary>bkz. REST-260 feature ağacı - host raporunda gösterilecek modüller. Sıra, host
    /// ekranındaki sütun sırasıdır; Procurement bilinçli olarak Inventory'nin hemen ardından gelir
    /// (onun ÇOCUĞUDUR - bkz. InventoryFeatureDefinitionProvider.CreateChild).</summary>
    private static readonly string[] ModuleFeatureNames =
    [
        InventoryFeatures.GroupName,
        InventoryFeatures.Procurement.Default,
        OrderFeatures.GroupName,
        RecipeFeatures.GroupName
    ];

    private readonly ITenantRepository _tenantRepository;
    private readonly ICurrentTenant _currentTenant;
    private readonly IFeatureChecker _featureChecker;
    private readonly IFeatureDefinitionManager _featureDefinitionManager;
    private readonly IStringLocalizerFactory _stringLocalizerFactory;

    public HostModuleAdoptionAppService(
        ITenantRepository tenantRepository,
        ICurrentTenant currentTenant,
        IFeatureChecker featureChecker,
        IFeatureDefinitionManager featureDefinitionManager,
        IStringLocalizerFactory stringLocalizerFactory)
    {
        _tenantRepository = tenantRepository;
        _currentTenant = currentTenant;
        _featureChecker = featureChecker;
        _featureDefinitionManager = featureDefinitionManager;
        _stringLocalizerFactory = stringLocalizerFactory;
    }

    public async Task<List<TenantModuleAdoptionDto>> GetListAsync()
    {
        // bkz. modül görünen adları - her modül KENDİ localization resource'unda (InventoryResource/
        // OrderResource/RecipeResource) tanımlı. Adları burada TEKRARLAMAK yerine feature TANIMINDAN
        // okunur: host'un bu raporda gördüğü ad, ABP'nin Feature Management ekranında gördüğü adla
        // otomatik olarak aynı kalır (tek kaynak).
        var displayNames = await ResolveDisplayNamesAsync();

        var tenants = await _tenantRepository.GetListAsync();
        var result = new List<TenantModuleAdoptionDto>();

        foreach (var tenant in tenants)
        {
            // bkz. TenantQuotaUsageAppService - Change() ZORUNLUDUR: HostBypassFeatureChecker
            // yalnızca CurrentTenant.Id boşken devreye girip varsayılanı döner, dolayısıyla
            // Change() olmadan HER kiracı için TÜM modüller "açık" görünürdü.
            using (_currentTenant.Change(tenant.Id, tenant.Name))
            {
                var modules = new List<ModuleAdoptionItemDto>();

                foreach (var featureName in ModuleFeatureNames)
                {
                    modules.Add(new ModuleAdoptionItemDto
                    {
                        FeatureName = featureName,
                        DisplayName = displayNames[featureName],
                        IsEnabled = await _featureChecker.IsEnabledAsync(featureName)
                    });
                }

                result.Add(new TenantModuleAdoptionDto
                {
                    TenantId = tenant.Id,
                    TenantName = tenant.Name,
                    Modules = modules
                });
            }
        }

        return result;
    }

    private async Task<Dictionary<string, string>> ResolveDisplayNamesAsync()
    {
        var displayNames = new Dictionary<string, string>();

        foreach (var featureName in ModuleFeatureNames)
        {
            var definition = await _featureDefinitionManager.GetOrNullAsync(featureName);

            // Tanım bulunamazsa (modül hiç yüklenmemişse) feature adının kendisi gösterilir -
            // sessizce boş bırakmak host'a "adı olmayan bir sütun" gösterirdi.
            displayNames[featureName] = definition?.DisplayName?.Localize(_stringLocalizerFactory)?.Value
                ?? featureName;
        }

        return displayNames;
    }
}
