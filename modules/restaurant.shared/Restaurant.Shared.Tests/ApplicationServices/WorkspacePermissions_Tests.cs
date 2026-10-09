using System.Linq;
using System.Threading.Tasks;
using Microsoft.Extensions.Localization;
using Restaurant.Shared.Permissions;
using Shouldly;
using Volo.Abp.Authorization.Permissions;
using Volo.Abp.Localization;
using Volo.Abp.MultiTenancy;
using Xunit;

namespace Restaurant.Shared.Tests.ApplicationServices;

/// <summary>
/// Yönetim ekranlarına giriş izninin tanımı. Frontend yönetim kabuğunu yalnız bu izne bakarak
/// açar; izin yanlış tarafta tanımlanırsa kiracı rollerine verilemez ve yöneticiler panelini kaybeder.
/// </summary>
public class WorkspacePermissions_Tests : SharedIntegrationTestBase
{
    private readonly IPermissionDefinitionManager _permissionDefinitionManager;
    private readonly IStringLocalizerFactory _stringLocalizerFactory;

    public WorkspacePermissions_Tests()
    {
        _permissionDefinitionManager = GetRequiredService<IPermissionDefinitionManager>();
        _stringLocalizerFactory = GetRequiredService<IStringLocalizerFactory>();
    }

    [Fact]
    public async Task Management_permission_should_be_listed_under_the_shared_group()
    {
        var groups = await _permissionDefinitionManager.GetGroupsAsync();
        var sharedGroup = groups.Single(g => g.Name == SharedPermissions.GroupName);

        sharedGroup.GetPermissionsWithChildren()
            .Select(p => p.Name)
            .ShouldContain(SharedPermissions.Workspaces.Management);
    }

    /// <summary>Host rol yönetimi yalnız host tarafındaki izinleri listeler; kiracı tarafı burada görünmez.</summary>
    [Theory]
    [InlineData(SharedPermissions.Workspaces.Default)]
    [InlineData(SharedPermissions.Workspaces.Management)]
    public async Task Workspace_permissions_should_be_tenant_side(string permissionName)
    {
        var permission = await _permissionDefinitionManager.GetAsync(permissionName);

        permission.MultiTenancySide.ShouldBe(MultiTenancySides.Tenant);
    }

    /// <summary>Çeviri eksikse ABP anahtarın kendisini döndürür; rol ekranında "Permission:…" görünür.</summary>
    [Theory]
    [InlineData("tr", "Yönetim Ekranlarına Giriş")]
    [InlineData("en", "Access Management Screens")]
    [InlineData("ru", "Доступ к экранам управления")]
    public async Task Management_permission_should_have_a_display_name_in_each_language(string culture, string expected)
    {
        var permission = await _permissionDefinitionManager.GetAsync(SharedPermissions.Workspaces.Management);

        using (CultureHelper.Use(culture))
        {
            permission.DisplayName.Localize(_stringLocalizerFactory).Value.ShouldBe(expected);
        }
    }
}
