using System.Threading.Tasks;
using Restaurant.Inventory.Features;
using Restaurant.Inventory.Permissions;
using Restaurant.Inventory.Tests.Fakes;
using Shouldly;
using Volo.Abp.Authorization.Permissions;
using Volo.Abp.Features;
using Volo.Abp.SimpleStateChecking;
using Xunit;

namespace Restaurant.Inventory.Tests.ApplicationServices;

/// <summary>
/// bkz. REST-261 - InventoryPermissionDefinitionProvider/ProcurementPermissionDefinitionProvider'daki
/// RequireFeatures bağının fiilen çalıştığını doğrular: iznin kendisi feature kapalıyken devre dışı
/// kalıyor mu (ABP dokümantasyonu bunu garanti etmiyor, tek tek her izne uygulanmış olmalı).
/// </summary>
public class Inventory_FeatureGating_Tests : InventoryIntegrationTestBase
{
    private readonly IPermissionDefinitionManager _permissionDefinitionManager;
    private readonly ISimpleStateCheckerManager<PermissionDefinition> _stateCheckerManager;
    private readonly FakeFeatureChecker _featureChecker;

    public Inventory_FeatureGating_Tests()
    {
        _permissionDefinitionManager = GetRequiredService<IPermissionDefinitionManager>();
        _stateCheckerManager = GetRequiredService<ISimpleStateCheckerManager<PermissionDefinition>>();
        _featureChecker = (FakeFeatureChecker)GetRequiredService<IFeatureChecker>();
    }

    private async Task<bool> IsPermissionEnabledAsync(string permissionName)
    {
        var permission = await _permissionDefinitionManager.GetAsync(permissionName);
        return await _stateCheckerManager.IsEnabledAsync(permission);
    }

    [Fact]
    public async Task Inventory_Permission_Should_Be_Disabled_When_Inventory_Feature_Disabled()
    {
        (await IsPermissionEnabledAsync(InventoryPermissions.Ingredients.Default)).ShouldBeTrue();

        _featureChecker.SetEnabled(InventoryFeatures.GroupName, false);
        try
        {
            (await IsPermissionEnabledAsync(InventoryPermissions.Ingredients.Default)).ShouldBeFalse();
            // bkz. RequireFeaturesRecursively - çocuk izin de bağımsız olarak bağlı.
            (await IsPermissionEnabledAsync(InventoryPermissions.Ingredients.View)).ShouldBeFalse();
        }
        finally
        {
            _featureChecker.SetEnabled(InventoryFeatures.GroupName, true);
        }
    }

    /// <summary>Procurement, Inventory'nin çocuğu: Inventory kapalıyken Procurement de kapalı olmalı, Procurement kendisi açık olsa bile.</summary>
    [Fact]
    public async Task Procurement_Permission_Should_Be_Disabled_When_Inventory_Feature_Disabled_Even_If_Procurement_Enabled()
    {
        _featureChecker.SetEnabled(InventoryFeatures.Procurement.Default, true);
        _featureChecker.SetEnabled(InventoryFeatures.GroupName, false);
        try
        {
            (await IsPermissionEnabledAsync(ProcurementPermissions.PurchaseOrders.Default)).ShouldBeFalse();
        }
        finally
        {
            _featureChecker.SetEnabled(InventoryFeatures.GroupName, true);
            _featureChecker.SetEnabled(InventoryFeatures.Procurement.Default, true);
        }
    }

    [Fact]
    public async Task Procurement_Permission_Should_Be_Disabled_When_Procurement_Feature_Disabled_Even_If_Inventory_Enabled()
    {
        _featureChecker.SetEnabled(InventoryFeatures.Procurement.Default, false);
        try
        {
            (await IsPermissionEnabledAsync(ProcurementPermissions.PurchaseOrders.Default)).ShouldBeFalse();
        }
        finally
        {
            _featureChecker.SetEnabled(InventoryFeatures.Procurement.Default, true);
        }
    }

    /// <summary>bkz. REST-260 kararı - Product/Shared çekirdek, hiç feature tanımlanmadı; ilgisiz bir feature kapansa bile diğer modüllerin izinleri etkilenmemeli (regresyon).</summary>
    [Fact]
    public async Task Inventory_Permission_Should_Stay_Enabled_When_Unrelated_Feature_Disabled()
    {
        (await IsPermissionEnabledAsync(InventoryPermissions.Ingredients.Default)).ShouldBeTrue();
    }
}
