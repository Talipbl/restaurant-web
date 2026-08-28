using System.Threading.Tasks;
using Restaurant.Order;
using Restaurant.Order.Features;
using Restaurant.Order.Tests.Fakes;
using Shouldly;
using Volo.Abp.Authorization.Permissions;
using Volo.Abp.Features;
using Volo.Abp.SimpleStateChecking;
using Xunit;

namespace Restaurant.Order.Tests.ApplicationServices;

/// <summary>
/// bkz. REST-261 - OrderPermissionDefinitionProvider'daki RequireFeatures bağının fiilen çalıştığını
/// doğrular (Inventory_FeatureGating_Tests İLE AYNI desen).
/// </summary>
public class Order_FeatureGating_Tests : OrderIntegrationTestBase
{
    private readonly IPermissionDefinitionManager _permissionDefinitionManager;
    private readonly ISimpleStateCheckerManager<PermissionDefinition> _stateCheckerManager;
    private readonly FakeFeatureChecker _featureChecker;

    public Order_FeatureGating_Tests()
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
    public async Task Order_Permission_Should_Be_Disabled_When_Order_Feature_Disabled()
    {
        (await IsPermissionEnabledAsync(OrderPermissions.Orders.Default)).ShouldBeTrue();

        _featureChecker.SetEnabled(OrderFeatures.GroupName, false);
        try
        {
            (await IsPermissionEnabledAsync(OrderPermissions.Orders.Default)).ShouldBeFalse();
            (await IsPermissionEnabledAsync(OrderPermissions.Orders.FireToKitchen)).ShouldBeFalse();
            (await IsPermissionEnabledAsync(OrderPermissions.Tables.Default)).ShouldBeFalse();
        }
        finally
        {
            _featureChecker.SetEnabled(OrderFeatures.GroupName, true);
        }
    }
}
