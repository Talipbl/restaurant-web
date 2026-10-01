using Restaurant.Devices.Permissions;
using Shouldly;
using System.Threading.Tasks;
using Volo.Abp.Authorization.Permissions;
using Volo.Abp.MultiTenancy;
using Xunit;

namespace Restaurant.Devices.Tests.ApplicationServices;

/// <summary>
/// bkz. REST-322 kabul kriteri 10 - izin tanımlarının host/kiracı tarafları <b>doğrudan</b>
/// test edilir.
///
/// <para>
/// <b>Neden doğrudan:</b> <c>MultiTenancySides</c> yanlış yazılırsa hiçbir şey patlamaz —
/// izin sessizce yanlış tarafa verilebilir hâle gelir ve sonuç ancak bir kiracı kendi dükkânını
/// habersiz kapattığında görülür. REST-281'de bütün kutu izinlerinin kiracıya konması tam da
/// böyle oldu: karar verilmedi, fark edilmedi.
/// </para>
/// </summary>
public class DevicesPermissionSides_Tests : DevicesIntegrationTestBase
{
    private readonly IPermissionDefinitionManager _permissionDefinitionManager;

    public DevicesPermissionSides_Tests()
    {
        _permissionDefinitionManager = GetRequiredService<IPermissionDefinitionManager>();
    }

    /// <summary>
    /// Kiracıda kalanlar: görme ve ONAY. Yürütme yetkisi kiracı tarafında bulunmamalı —
    /// bulunursa host'un yürütme tekeli anlamını yitirir.
    /// </summary>
    [Theory]
    [InlineData(DevicesPermissions.BranchBoxes.Default)]
    [InlineData(DevicesPermissions.BranchBoxes.ApproveCutover)]
    [InlineData(DevicesPermissions.BranchBoxes.RevokeCutoverApproval)]
    [InlineData(DevicesPermissions.BranchBoxes.AbortCutover)]
    public async Task Tenant_permissions_should_be_tenant_side(string permissionName)
    {
        var permission = await GetAsync(permissionName);

        permission.MultiTenancySide.ShouldBe(MultiTenancySides.Tenant);
    }

    /// <summary>
    /// Host izinleri <b>yalnız</b> host tarafında. Pratik sonucu: kiracı rollerine hiç
    /// verilemezler, yani kiracı kendi dükkânını habersiz kapatamaz ve host'un yürütme yetkisi
    /// kiracı tarafına sızmaz.
    /// </summary>
    [Theory]
    [InlineData(DevicesPermissions.HostBranchBoxes.Default)]
    [InlineData(DevicesPermissions.HostBranchBoxes.Create)]
    [InlineData(DevicesPermissions.HostBranchBoxes.Update)]
    [InlineData(DevicesPermissions.HostBranchBoxes.ManageCredentials)]
    [InlineData(DevicesPermissions.HostBranchBoxes.Prepare)]
    [InlineData(DevicesPermissions.HostBranchBoxes.Activate)]
    [InlineData(DevicesPermissions.HostBranchBoxes.Revoke)]
    [InlineData(DevicesPermissions.HostBranchBoxes.EmergencyRevoke)]
    [InlineData(DevicesPermissions.HostBranchBoxes.CompleteRecovery)]
    [InlineData(DevicesPermissions.HostBranchBoxes.AbortCutover)]
    public async Task Host_permissions_should_be_host_side(string permissionName)
    {
        var permission = await GetAsync(permissionName);

        permission.MultiTenancySide.ShouldBe(MultiTenancySides.Host);
    }

    /// <summary>
    /// bkz. REST-322 - kiracı tarafında YÜRÜTME izni kalmadığının kapısı. Eski adlar host'a
    /// çevrilmedi, kaldırıldı: kalıcı izin atamalarının anlamı sessizce değişmemeli, ama
    /// kiracıda duran bir "Activate" da kalmamalı.
    /// </summary>
    [Theory]
    [InlineData("Devices.BranchBoxes.Create")]
    [InlineData("Devices.BranchBoxes.Update")]
    [InlineData("Devices.BranchBoxes.ManageCredentials")]
    [InlineData("Devices.BranchBoxes.Revoke")]
    [InlineData("Devices.BranchBoxes.Activate")]
    [InlineData("Devices.BranchBoxes.EmergencyRevoke")]
    [InlineData("Devices.BranchBoxes.CompleteRecovery")]
    public async Task Execution_permissions_should_not_exist_on_the_tenant_side(string permissionName)
    {
        (await _permissionDefinitionManager.GetOrNullAsync(permissionName)).ShouldBeNull();
    }

    private async Task<PermissionDefinition> GetAsync(string permissionName)
    {
        return await _permissionDefinitionManager.GetOrNullAsync(permissionName)
            ?? throw new Xunit.Sdk.XunitException($"İzin tanımı bulunamadı: {permissionName}");
    }
}
