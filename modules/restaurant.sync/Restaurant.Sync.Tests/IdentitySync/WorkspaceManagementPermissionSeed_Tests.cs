using Restaurant.Shared.Permissions;
using Shouldly;
using System;
using System.Linq;
using System.Security.Claims;
using System.Threading.Tasks;
using Volo.Abp.Authorization.Permissions;
using Volo.Abp.Data;
using Volo.Abp.Domain.Repositories;
using Volo.Abp.Identity;
using Volo.Abp.MultiTenancy;
using Volo.Abp.PermissionManagement;
using Volo.Abp.Security.Claims;
using Xunit;

namespace Restaurant.Sync.Tests.IdentitySync;

/// <summary>
/// Yönetim ekranlarına giriş izninin kiracılara dağılımı.
///
/// <para>
/// İzni admin rolüne ABP'nin kendi seed katkıcısı verir: veritabanı güncellemesi her kiracı için
/// bu katkıcıyı çalıştırır. Kiracının kendi rollerine izin otomatik verilmez; garson rolü de
/// alırsa yönetim ekranı kısıtlaması işletme elle kaldırana kadar hiç çalışmaz.
/// </para>
/// <para>
/// Test bu modülde: rol, izin kaydı ve izin denetimi Identity ve PermissionManagement şemasını
/// ister ve bu şemayla kurulan test host'u Sync testlerininki.
/// </para>
/// </summary>
public class WorkspaceManagementPermissionSeed_Tests : SyncIntegrationTestBase
{
    private const string AdminRoleName = "admin";
    private const string WaiterRoleName = "Garson";
    private const string ManagerRoleName = "Müdür";

    private readonly PermissionDataSeedContributor _permissionSeedContributor;
    private readonly IRepository<PermissionGrant, Guid> _permissionGrantRepository;
    private readonly IIdentityRoleRepository _roleRepository;
    // Test host'u arayüzü her zaman izin veren sahte denetleyiciyle değiştirir; gerçek kararı ABP'nin
    // kendi denetleyicisi verir.
    private readonly PermissionChecker _permissionChecker;
    private readonly ICurrentTenant _currentTenant;

    public WorkspaceManagementPermissionSeed_Tests()
    {
        _permissionSeedContributor = GetRequiredService<PermissionDataSeedContributor>();
        _permissionGrantRepository = GetRequiredService<IRepository<PermissionGrant, Guid>>();
        _roleRepository = GetRequiredService<IIdentityRoleRepository>();
        _permissionChecker = GetRequiredService<PermissionChecker>();
        _currentTenant = GetRequiredService<ICurrentTenant>();
    }

    [Fact]
    public async Task Should_Grant_Management_Access_To_Admin_Role_When_Existing_Tenant_Is_Seeded()
    {
        var tenantId = Guid.NewGuid();
        await InsertRoleAsync(tenantId, AdminRoleName);
        // Var olan kiracı: admin rolünün önceki seed'lerden kalmış başka izinleri var.
        await InsertRoleGrantAsync(tenantId, SharedPermissions.BusinessDay.View, AdminRoleName);

        await SeedAsync(tenantId);

        (await CountManagementGrantsAsync(tenantId, AdminRoleName)).ShouldBe(1);
    }

    [Fact]
    public async Task Should_Grant_Management_Access_To_Admin_Role_When_New_Tenant_Is_Seeded()
    {
        var tenantId = Guid.NewGuid();

        await SeedAsync(tenantId);

        (await CountManagementGrantsAsync(tenantId, AdminRoleName)).ShouldBe(1);
    }

    [Fact]
    public async Task Should_Not_Duplicate_Grant_When_Seed_Runs_Twice()
    {
        var tenantId = Guid.NewGuid();

        await SeedAsync(tenantId);
        await Should.NotThrowAsync(() => SeedAsync(tenantId));

        (await CountManagementGrantsAsync(tenantId, AdminRoleName)).ShouldBe(1);
    }

    [Fact]
    public async Task Should_Not_Grant_Management_Access_To_Tenant_Defined_Role_When_Seeded()
    {
        var tenantId = Guid.NewGuid();
        await InsertRoleAsync(tenantId, WaiterRoleName);

        await SeedAsync(tenantId);

        (await CountManagementGrantsAsync(tenantId, WaiterRoleName)).ShouldBe(0);
    }

    [Fact]
    public async Task Should_Pass_Check_When_User_Role_Has_The_Grant()
    {
        var tenantId = Guid.NewGuid();
        await InsertRoleAsync(tenantId, ManagerRoleName);
        // Rol yönetimi ekranı izni bu kayıtla saklar; test host'unda rol izin yöneticisi yüklü değil.
        await InsertRoleGrantAsync(tenantId, SharedPermissions.Workspaces.Management, ManagerRoleName);

        (await IsGrantedAsync(tenantId, ManagerRoleName)).ShouldBeTrue();
    }

    [Fact]
    public async Task Should_Fail_Check_When_User_Role_Lacks_The_Grant()
    {
        var tenantId = Guid.NewGuid();
        await InsertRoleAsync(tenantId, WaiterRoleName);
        await SeedAsync(tenantId);

        (await IsGrantedAsync(tenantId, WaiterRoleName)).ShouldBeFalse();
    }

    private async Task SeedAsync(Guid tenantId)
    {
        using (_currentTenant.Change(tenantId))
        {
            await WithUnitOfWorkAsync(() => _permissionSeedContributor.SeedAsync(new DataSeedContext(tenantId)));
        }
    }

    private async Task InsertRoleAsync(Guid tenantId, string roleName)
    {
        using (_currentTenant.Change(tenantId))
        {
            await WithUnitOfWorkAsync(() =>
                _roleRepository.InsertAsync(new IdentityRole(Guid.NewGuid(), roleName, tenantId)));
        }
    }

    private async Task InsertRoleGrantAsync(Guid tenantId, string permissionName, string roleName)
    {
        using (_currentTenant.Change(tenantId))
        {
            await WithUnitOfWorkAsync(() => _permissionGrantRepository.InsertAsync(new PermissionGrant(
                Guid.NewGuid(), permissionName, RolePermissionValueProvider.ProviderName, roleName, tenantId)));
        }
    }

    private async Task<int> CountManagementGrantsAsync(Guid tenantId, string roleName)
    {
        var count = 0;
        using (_currentTenant.Change(tenantId))
        {
            await WithUnitOfWorkAsync(async () =>
            {
                var grants = await _permissionGrantRepository.GetListAsync();
                count = grants.Count(g =>
                    g.Name == SharedPermissions.Workspaces.Management &&
                    g.ProviderName == RolePermissionValueProvider.ProviderName &&
                    g.ProviderKey == roleName &&
                    g.TenantId == tenantId);
            });
        }

        return count;
    }

    private async Task<bool> IsGrantedAsync(Guid tenantId, string roleName)
    {
        var principal = new ClaimsPrincipal(new ClaimsIdentity(new[]
        {
            new Claim(AbpClaimTypes.UserId, Guid.NewGuid().ToString()),
            new Claim(AbpClaimTypes.TenantId, tenantId.ToString()),
            new Claim(AbpClaimTypes.Role, roleName)
        }, "Test"));

        var granted = false;
        using (_currentTenant.Change(tenantId))
        {
            await WithUnitOfWorkAsync(async () =>
            {
                granted = await _permissionChecker.IsGrantedAsync(principal, SharedPermissions.Workspaces.Management);
            });
        }

        return granted;
    }
}
