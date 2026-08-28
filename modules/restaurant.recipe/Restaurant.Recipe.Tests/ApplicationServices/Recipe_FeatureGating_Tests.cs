using System.Threading.Tasks;
using Restaurant.Recipes.Features;
using Restaurant.Recipes.Permissions;
using Restaurant.Recipes.Tests.Fakes;
using Shouldly;
using Volo.Abp.Authorization.Permissions;
using Volo.Abp.Features;
using Volo.Abp.SimpleStateChecking;
using Xunit;

namespace Restaurant.Recipes.Tests.ApplicationServices;

/// <summary>
/// bkz. REST-261 - RecipePermissionDefinitionProvider'daki RequireFeatures bağının fiilen çalıştığını
/// doğrular (Inventory_FeatureGating_Tests İLE AYNI desen).
/// </summary>
public class Recipe_FeatureGating_Tests : RecipeIntegrationTestBase
{
    private readonly IPermissionDefinitionManager _permissionDefinitionManager;
    private readonly ISimpleStateCheckerManager<PermissionDefinition> _stateCheckerManager;
    private readonly FakeFeatureChecker _featureChecker;

    public Recipe_FeatureGating_Tests()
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
    public async Task Recipe_Permission_Should_Be_Disabled_When_Recipe_Feature_Disabled()
    {
        (await IsPermissionEnabledAsync(RecipePermissions.Recipes.Default)).ShouldBeTrue();

        _featureChecker.SetEnabled(RecipeFeatures.GroupName, false);
        try
        {
            (await IsPermissionEnabledAsync(RecipePermissions.Recipes.Default)).ShouldBeFalse();
            (await IsPermissionEnabledAsync(RecipePermissions.Recipes.CalculateCost)).ShouldBeFalse();
        }
        finally
        {
            _featureChecker.SetEnabled(RecipeFeatures.GroupName, true);
        }
    }
}
