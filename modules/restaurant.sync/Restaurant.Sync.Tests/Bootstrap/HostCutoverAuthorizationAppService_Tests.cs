using Microsoft.AspNetCore.Authorization;
using Restaurant.Devices.Permissions;
using Restaurant.Devices.Services;
using Restaurant.Sync.Application.Services;
using Restaurant.Sync.Services;
using Shouldly;
using System;
using System.Reflection;
using System.Threading.Tasks;
using Volo.Abp.MultiTenancy;
using Xunit;

namespace Restaurant.Sync.Tests.Bootstrap;

/// <summary>Host'un kiracı onayını doğru kiracı bağlamında okuyabildiğini doğrular.</summary>
public class HostCutoverAuthorizationAppService_Tests : SyncIntegrationTestBase
{
    private readonly IHostCutoverAuthorizationAppService _hostAppService;
    private readonly BranchBoxManager _boxManager;
    private readonly ICurrentTenant _currentTenant;

    public HostCutoverAuthorizationAppService_Tests()
    {
        _hostAppService = GetRequiredService<IHostCutoverAuthorizationAppService>();
        _boxManager = GetRequiredService<BranchBoxManager>();
        _currentTenant = GetRequiredService<ICurrentTenant>();
    }

    [Fact]
    public async Task Host_should_read_open_authorization_across_tenant_boundary()
    {
        var tenantId = Guid.NewGuid();
        var organizationUnitId = Guid.NewGuid();
        Guid boxId = default;
        Guid authorizationId = default;

        using (_currentTenant.Change(tenantId))
        {
            await WithUnitOfWorkAsync(async () =>
            {
                boxId = (await _boxManager.CreateAsync(organizationUnitId, "Kiracı kutusu")).Id;
            });

            authorizationId = (await ApproveCutoverAsync(organizationUnitId, boxId)).Id;
        }

        await WithUnitOfWorkAsync(async () =>
        {
            _currentTenant.Id.ShouldBeNull();

            var authorization = await _hostAppService.GetOpenForBoxAsync(boxId);

            authorization.ShouldNotBeNull();
            authorization.Id.ShouldBe(authorizationId);
            authorization.BranchBoxId.ShouldBe(boxId);
            authorization.OrganizationUnitId.ShouldBe(organizationUnitId);
            authorization.IsOpen.ShouldBeTrue();
        });
    }

    [Fact]
    public void Host_read_should_require_host_branch_box_permission()
    {
        var method = typeof(HostCutoverAuthorizationAppService)
            .GetMethod(nameof(HostCutoverAuthorizationAppService.GetOpenForBoxAsync))!;

        var authorize = method.GetCustomAttribute<AuthorizeAttribute>();

        authorize.ShouldNotBeNull();
        authorize.Policy.ShouldBe(DevicesPermissions.HostBranchBoxes.Default);
    }
}
