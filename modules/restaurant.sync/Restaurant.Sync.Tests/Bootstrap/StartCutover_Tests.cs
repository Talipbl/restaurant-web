using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.Localization;
using Restaurant.Devices.Entities;
using Restaurant.Devices.Enums;
using Restaurant.Devices.Permissions;
using Restaurant.Devices.Services;
using Restaurant.Shared.Data;
using Restaurant.Shared.Organizations;
using Restaurant.Sync.Application.Services;
using Restaurant.Sync.Bootstrap;
using Restaurant.Sync.Dtos;
using Restaurant.Sync.Entities;
using Restaurant.Sync.Localization;
using Restaurant.Sync.Services;
using Shouldly;
using System;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using Volo.Abp;
using Volo.Abp.Data;
using Volo.Abp.Domain.Repositories;
using Volo.Abp.MultiTenancy;
using Xunit;

namespace Restaurant.Sync.Tests.Bootstrap;

/// <summary>
/// Geçişi başlat: host'un tek geçiş eylemi. Kutu <c>Enrolled</c>/<c>Failed</c> iken paketi hazırlar ve
/// şubeyi kilitler, <c>Ready</c> iken aktivasyonu yeniden dener. Kutu bir kiracıda kurulur, eylem
/// host'tan (kiracılar arası) çağrılır.
/// </summary>
public class StartCutover_Tests : SyncIntegrationTestBase
{
    private readonly IHostBranchBootstrapAppService _hostAppService;
    private readonly BranchBoxManager _boxManager;
    private readonly ICurrentTenant _currentTenant;
    private readonly IDataFilter _dataFilter;

    private readonly Guid _tenantId = Guid.NewGuid();
    private readonly Guid _branchId = Guid.NewGuid();

    public StartCutover_Tests()
    {
        _hostAppService = GetRequiredService<IHostBranchBootstrapAppService>();
        _boxManager = GetRequiredService<BranchBoxManager>();
        _currentTenant = GetRequiredService<ICurrentTenant>();
        _dataFilter = GetRequiredService<IDataFilter>();
    }

    [Fact]
    public async Task Should_Prepare_Package_For_Enrolled_Box()
    {
        var boxId = await CreateEnrolledBoxAsync(approve: true);

        var result = await StartAsync(boxId);

        result.Step.ShouldBe(StartCutoverStep.PackagePrepared);
        var package = await GetPackageAsync(result.PackageId!.Value);
        package.Status.ShouldBe(BootstrapPackageStatus.Ready);
        (await GetAuthorizationAsync(boxId)).BoundPackageId.ShouldBe(package.Id);
        (await IsCutoverLockedAsync()).ShouldBeTrue();
    }

    [Fact]
    public async Task Should_Reject_Without_Tenant_Approval()
    {
        var boxId = await CreateEnrolledBoxAsync(approve: false);

        var exception = await Should.ThrowAsync<BusinessException>(() => StartAsync(boxId));

        exception.Code.ShouldBe(SyncErrorCodes.CutoverAuthorizationMissing);
        (await IsCutoverLockedAsync()).ShouldBeFalse();
    }

    /// <summary>Süre kilitten önce denetlenir: süresi dolmuş onayla şube hiç kilitlenmez, paket üretilmez.</summary>
    [Fact]
    public async Task Should_Reject_Expired_Approval_Before_Locking_Branch()
    {
        var boxId = await CreateEnrolledBoxAsync(approve: true);
        await ExpireApprovalAsync(boxId);

        var exception = await Should.ThrowAsync<BusinessException>(() => StartAsync(boxId));

        exception.Code.ShouldBe(SyncErrorCodes.CutoverAuthorizationExpired);
        (await IsCutoverLockedAsync()).ShouldBeFalse();
        (await GetPackagesAsync(boxId)).ShouldBeEmpty();
    }

    /// <summary>Kendiliğinden aktivasyon düşüp kutu <c>Ready</c>'de kaldıysa Geçişi başlat aktive eder.</summary>
    [Fact]
    public async Task Should_Retry_Activation_For_Ready_Box()
    {
        var boxId = await CreateEnrolledBoxAsync(approve: true);
        await StartAsync(boxId);
        await InTenantAsync(async () =>
        {
            await _boxManager.BeginBootstrapAsync(boxId);
            await _boxManager.MarkBootstrapReadyAsync(boxId);
            return await _boxManager.RecordActivationFailureAsync(boxId, SyncErrorCodes.BootstrapAutomaticActivationFailed);
        });

        var result = await StartAsync(boxId);

        result.Step.ShouldBe(StartCutoverStep.Activated);
        var box = await GetBoxAsync(boxId);
        box.Status.ShouldBe(BranchBoxStatus.Active);
        box.BootstrapFailureCode.ShouldBeNull();
        (await GetAuthorizationAsync(boxId)).ConsumedAt.ShouldNotBeNull();
        (await IsCutoverLockedAsync()).ShouldBeFalse();
    }

    [Fact]
    public async Task Should_Prepare_New_Package_For_Failed_Box()
    {
        var boxId = await CreateEnrolledBoxAsync(approve: true);
        var first = await StartAsync(boxId);
        await InTenantAsync(async () =>
        {
            await _boxManager.BeginBootstrapAsync(boxId);
            await _boxManager.MarkBootstrapFailedAsync(boxId, SyncErrorCodes.BootstrapHashMismatch);
            return true;
        });

        var result = await StartAsync(boxId);

        result.Step.ShouldBe(StartCutoverStep.PackagePrepared);
        result.PackageId.ShouldNotBe(first.PackageId);
        (await GetPackageAsync(result.PackageId!.Value)).Status.ShouldBe(BootstrapPackageStatus.Ready);
        (await GetPackageAsync(first.PackageId!.Value)).Status.ShouldBe(BootstrapPackageStatus.Expired);
        (await GetAuthorizationAsync(boxId)).BoundPackageId.ShouldBe(result.PackageId);
    }

    /// <summary>Engel varken Geçişi başlat çalışmaz ve engeli adıyla söyler; şube kilitlenmez.</summary>
    [Fact]
    public async Task Should_Reject_And_Name_Blocker_When_Readiness_Has_Blocker()
    {
        var boxId = await CreateEnrolledBoxAsync(approve: true, saleEnabledProduct: false);
        var expectedName = GetRequiredService<IStringLocalizer<SyncResource>>()[
            BootstrapCutoverBlockers.LocalizationKey(BootstrapCutoverBlockers.NoSaleEnabledProducts)].Value;

        var exception = await Should.ThrowAsync<BusinessException>(() => StartAsync(boxId));

        exception.Code.ShouldBe(SyncErrorCodes.BootstrapCutoverPreconditionsFailed);
        exception.Data["Blockers"].ShouldBe(expectedName);
        (await IsCutoverLockedAsync()).ShouldBeFalse();
    }

    /// <summary>
    /// Başlatmak aktivasyonu da yürüttüğü için iki izin birlikte istenir; ABP metottaki bütün
    /// <c>[Authorize]</c> özniteliklerini birlikte uygular (test host'u izinleri her zaman verir).
    /// </summary>
    [Fact]
    public void Should_Require_Both_Prepare_And_Activate_Permissions()
    {
        var policies = typeof(HostBranchBootstrapAppService)
            .GetMethod(nameof(HostBranchBootstrapAppService.StartCutoverAsync))!
            .GetCustomAttributes<AuthorizeAttribute>()
            .Select(x => x.Policy)
            .OrderBy(x => x)
            .ToArray();

        policies.ShouldBe(new[]
        {
            DevicesPermissions.HostBranchBoxes.Activate,
            DevicesPermissions.HostBranchBoxes.Prepare
        }.OrderBy(x => x).ToArray());
    }

    /* ========================================
     * KURULUM
     * ======================================== */

    private Task<StartCutoverResultDto> StartAsync(Guid boxId) =>
        WithResultAsync(() => _hostAppService.StartCutoverAsync(new StartCutoverDto { BoxId = boxId }));

    private async Task<Guid> CreateEnrolledBoxAsync(bool approve, bool saleEnabledProduct = true)
    {
        var boxId = await InTenantAsync(async () =>
        {
            var box = await _boxManager.CreateAsync(_branchId, "Kutu");
            var token = await _boxManager.IssueEnrollmentTokenAsync(box.Id);
            await _boxManager.EnrollAsync(box.Id, token);
            return box.Id;
        });

        using (_currentTenant.Change(_tenantId))
        {
            if (approve)
            {
                await ApproveCutoverAsync(_branchId, boxId);
            }

            if (saleEnabledProduct)
            {
                await CreateSaleEnabledProductAsync(_branchId);
            }
        }

        return boxId;
    }

    private async Task ExpireApprovalAsync(Guid boxId)
    {
        await InTenantAsync(async () =>
        {
            var repository = GetRequiredService<IRepository<BranchBoxCutoverAuthorization, Guid>>();
            var authorization = (await repository.GetListAsync(x => x.BranchBoxId == boxId)).Single();
            typeof(BranchBoxCutoverAuthorization)
                .GetProperty(nameof(BranchBoxCutoverAuthorization.ExpiresAt))!
                .SetValue(authorization, DateTime.Now.AddHours(-1));
            await repository.UpdateAsync(authorization, autoSave: true);
            return true;
        });
    }

    private Task<BranchBox> GetBoxAsync(Guid boxId) =>
        InTenantAsync(() => GetRequiredService<IRepository<BranchBox, Guid>>().GetAsync(boxId));

    private Task<BranchBootstrapPackage> GetPackageAsync(Guid packageId) =>
        InTenantAsync(() => GetRequiredService<IRepository<BranchBootstrapPackage, Guid>>().GetAsync(packageId));

    private Task<System.Collections.Generic.List<BranchBootstrapPackage>> GetPackagesAsync(Guid boxId) =>
        InTenantAsync(() => GetRequiredService<IRepository<BranchBootstrapPackage, Guid>>()
            .GetListAsync(x => x.BranchBoxId == boxId));

    private Task<BranchBoxCutoverAuthorization> GetAuthorizationAsync(Guid boxId) =>
        InTenantAsync(async () => (await GetRequiredService<IRepository<BranchBoxCutoverAuthorization, Guid>>()
            .GetListAsync(x => x.BranchBoxId == boxId)).Single());

    private Task<bool> IsCutoverLockedAsync() =>
        InTenantAsync(() => GetRequiredService<BranchOperationStateManager>().IsCutoverLockedAsync(_branchId));

    private async Task<T> InTenantAsync<T>(Func<Task<T>> action)
    {
        using (_currentTenant.Change(_tenantId))
        using (_dataFilter.Disable<IMultiOrganizationUnit>())
        {
            return await WithResultAsync(action);
        }
    }

    private async Task<T> WithResultAsync<T>(Func<Task<T>> action)
    {
        T result = default!;
        await WithUnitOfWorkAsync(async () => result = await action());

        return result;
    }
}
