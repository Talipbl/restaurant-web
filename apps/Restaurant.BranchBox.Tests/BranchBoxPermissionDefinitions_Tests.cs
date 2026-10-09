using System.Threading.Tasks;
using Restaurant.Shared.Permissions;
using Shouldly;
using Volo.Abp.Authorization.Permissions;
using Volo.Abp.MultiTenancy;
using Xunit;

namespace Restaurant.BranchBox.Tests;

/// <summary>
/// Kutu, buluttan inen rol izinlerini ancak izni tanıyorsa uygular: tanımı olmayan izin kaydı
/// denetimde yok sayılır. Kutunun modül kompozisyonu buluttan farklı olduğu için tanımın kutuda da
/// yüklendiği ayrıca sınanır.
/// </summary>
public class BranchBoxPermissionDefinitions_Tests : BranchBoxIntegrationTestBase
{
    [Fact]
    public async Task Should_Define_Management_Workspace_Permission_In_Box()
    {
        var permissionDefinitionManager = GetRequiredService<IPermissionDefinitionManager>();

        var permission = await permissionDefinitionManager.GetOrNullAsync(SharedPermissions.Workspaces.Management);

        permission.ShouldNotBeNull();
        permission.MultiTenancySide.ShouldBe(MultiTenancySides.Tenant);
    }
}
