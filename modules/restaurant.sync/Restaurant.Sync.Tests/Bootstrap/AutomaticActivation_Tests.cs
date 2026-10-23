using Microsoft.Extensions.DependencyInjection;
using Restaurant.Devices.Entities;
using Restaurant.Devices.Enums;
using Restaurant.Devices.Services;
using Restaurant.Shared.Data;
using Restaurant.Shared.Organizations;
using Restaurant.Sync.Bootstrap;
using Restaurant.Sync.Dtos;
using Restaurant.Sync.Entities;
using Restaurant.Sync.Services;
using Shouldly;
using System;
using System.Linq;
using System.Security.Claims;
using System.Threading.Tasks;
using Volo.Abp.Data;
using Volo.Abp.Domain.Repositories;
using Volo.Abp.MultiTenancy;
using Volo.Abp.Security.Claims;
using Volo.Abp.Uow;
using Xunit;

namespace Restaurant.Sync.Tests.Bootstrap;

/// <summary>
/// Kendiliğinden aktivasyon: bulut kutunun aktarımını tam bulup kutuyu <c>Ready</c> yaptığında,
/// pakete bağlı ve geri alınmamış bir kiracı onayı varsa kutuyu ek bir host eylemi olmadan aktive
/// eder. Kutu bir kiracıda kurulur, paketi bir host kullanıcısı hazırlar (üretimdeki gibi).
///
/// <para>
/// Test host'u transaction'ı kapatır: hata yolunda geri alınan yazımlar (ör. tüketilen onay)
/// burada geri alınmaz. Testler bu yüzden yalnız kutunun durumunu, hata kodunu ve denetim kaydını
/// doğrular; <c>Ready</c> kararının ayrı iş birimindeki yazımı kod okumasıyla doğrulanır.
/// </para>
/// </summary>
public class AutomaticActivation_Tests : SyncIntegrationTestBase
{
    private readonly IBranchBootstrapAppService _appService;
    private readonly IHostBranchBootstrapAppService _hostAppService;
    private readonly BranchCutoverActivator _activator;
    private readonly BranchBoxManager _boxManager;
    private readonly BranchBootstrapPackageBuilder _builder;
    private readonly CutoverAuthorizationManager _authorizationManager;
    private readonly CutoverConsumeInterleaving _interleaving;
    private readonly ICurrentTenant _currentTenant;
    private readonly IDataFilter _dataFilter;

    private readonly Guid _tenantId = Guid.NewGuid();
    private readonly Guid _branchId = Guid.NewGuid();
    private readonly Guid _hostUserId = Guid.NewGuid();

    public AutomaticActivation_Tests()
    {
        _appService = GetRequiredService<IBranchBootstrapAppService>();
        _hostAppService = GetRequiredService<IHostBranchBootstrapAppService>();
        _activator = GetRequiredService<BranchCutoverActivator>();
        _boxManager = GetRequiredService<BranchBoxManager>();
        _builder = GetRequiredService<BranchBootstrapPackageBuilder>();
        _authorizationManager = GetRequiredService<CutoverAuthorizationManager>();
        _interleaving = GetRequiredService<CutoverConsumeInterleaving>();
        _currentTenant = GetRequiredService<ICurrentTenant>();
        _dataFilter = GetRequiredService<IDataFilter>();
    }

    [Fact]
    public async Task Should_Activate_And_Release_Lock_When_Transfer_Is_Complete()
    {
        var (boxId, credential) = await PrepareSyncingBoxAsync();
        var manifest = await GetManifestAsync(boxId, credential);
        (await IsCutoverLockedAsync()).ShouldBeTrue();

        var result = await AsBoxAsync(() => _appService.CompleteAsync(Completion(boxId, credential, manifest)));

        result.IsReady.ShouldBeTrue();
        var box = await GetBoxAsync(boxId);
        box.Status.ShouldBe(BranchBoxStatus.Active);
        box.BootstrapFailureCode.ShouldBeNull();
        (await IsCutoverLockedAsync()).ShouldBeFalse();
        (await GetAuthorizationAsync(boxId)).ConsumedAt.ShouldNotBeNull();
    }

    /// <summary>Onayın süresi geçişi başlatmak içindir; başlamış geçişin aktivasyonunu durdurmaz.</summary>
    [Fact]
    public async Task Should_Activate_When_Approval_Expired_During_Transfer()
    {
        var (boxId, credential) = await PrepareSyncingBoxAsync();
        var manifest = await GetManifestAsync(boxId, credential);
        await ExpireApprovalAsync(boxId);

        await AsBoxAsync(() => _appService.CompleteAsync(Completion(boxId, credential, manifest)));

        (await GetBoxAsync(boxId)).Status.ShouldBe(BranchBoxStatus.Active);
    }

    [Fact]
    public async Task Should_Not_Activate_When_Approval_Revoked_During_Transfer()
    {
        var (boxId, credential) = await PrepareSyncingBoxAsync();
        var manifest = await GetManifestAsync(boxId, credential);
        var authorization = await GetAuthorizationAsync(boxId);
        await InTenantAsync(async () =>
        {
            GetRequiredService<IOrganizationUnitScopeProvider>().CommitAccessibleOrganizationUnitIds(new[] { _branchId });
            await _authorizationManager.RevokeAsync(authorization.Id, "Müdür vazgeçti");
            return true;
        });

        var result = await AsBoxAsync(() => _appService.CompleteAsync(Completion(boxId, credential, manifest)));

        result.IsReady.ShouldBeTrue();
        var box = await GetBoxAsync(boxId);
        box.Status.ShouldBe(BranchBoxStatus.Ready);
        box.BootstrapFailureCode.ShouldBe(SyncErrorCodes.CutoverAuthorizationMissing);
        (await IsCutoverLockedAsync()).ShouldBeTrue();

        var rejection = (await GetActivationAuditAsync(boxId)).Single();
        rejection.IsSuccessful.ShouldBeFalse();
        rejection.ActorSide.ShouldBe(BranchBoxActorSide.Machine);
        rejection.FailureCode.ShouldBe(SyncErrorCodes.CutoverAuthorizationMissing);
    }

    /// <summary>
    /// Aktivasyon düşünce kutu <c>Ready</c> kalır ve sebep, kutu ekranının gösterdiği
    /// <c>BootstrapFailureCode</c> alanına yazılır (<c>BranchBoxDto</c> aynı adlı alanı taşır).
    /// </summary>
    [Fact]
    public async Task Should_Keep_Ready_And_Record_Reason_When_Activation_Fails()
    {
        var (boxId, credential) = await PrepareSyncingBoxAsync();
        var manifest = await GetManifestAsync(boxId, credential);

        // Onay başka bir pakete bağlanmış: kutunun uyguladığı paketle aktivasyon reddedilir.
        await InTenantAsync(async () =>
            await _authorizationManager.BindToPackageAsync(_branchId, boxId, Guid.NewGuid()));

        var result = await AsBoxAsync(() => _appService.CompleteAsync(Completion(boxId, credential, manifest)));

        result.IsReady.ShouldBeTrue();
        var box = await GetBoxAsync(boxId);
        box.Status.ShouldBe(BranchBoxStatus.Ready);
        box.BootstrapFailureCode.ShouldBe(SyncErrorCodes.CutoverAuthorizationPackageMismatch);
    }

    [Fact]
    public async Task Should_Audit_Automatic_Activation_With_Initiating_Host_User()
    {
        var (boxId, credential) = await PrepareSyncingBoxAsync();
        var manifest = await GetManifestAsync(boxId, credential);

        await AsBoxAsync(() => _appService.CompleteAsync(Completion(boxId, credential, manifest)));

        var activation = (await GetActivationAuditAsync(boxId)).Single();
        activation.IsSuccessful.ShouldBeTrue();
        activation.ActorSide.ShouldBe(BranchBoxActorSide.Machine);
        activation.CreatorId.ShouldBe(_hostUserId);
    }

    /// <summary>
    /// İki sıra: biri onayı okuduktan sonra ve yazmadan önce öbürü tamamlanır. İçeride tamamlanan
    /// kazanır; dıştaki onayın <c>ConcurrencyStamp</c>'ine çarpar. Kaybeden kendiliğinden yol hata
    /// yutar ve kutuya kod yazmaz; kaybeden host isteği eşzamanlılık hatası alır.
    /// </summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Should_Consume_Approval_Once_When_Host_And_Automatic_Activation_Race(bool hostWins)
    {
        var boxId = await PrepareReadyBoxAsync();

        try
        {
            if (hostWins)
            {
                _interleaving.Arm(async () =>
                {
                    using (GetRequiredService<ICurrentPrincipalAccessor>().Change(HostPrincipal()))
                    {
                        await InNewUnitOfWorkAsync(() =>
                            _hostAppService.StartCutoverAsync(new StartCutoverDto { BoxId = boxId }));
                    }
                });

                await _activator.TryActivateAutomaticallyAsync(boxId);
            }
            else
            {
                _interleaving.Arm(() => _activator.TryActivateAutomaticallyAsync(boxId));

                await Should.ThrowAsync<AbpDbConcurrencyException>(() => WithUnitOfWorkAsync(() =>
                    _hostAppService.StartCutoverAsync(new StartCutoverDto { BoxId = boxId })));
            }
        }
        finally
        {
            _interleaving.Disarm();
        }

        var box = await GetBoxAsync(boxId);
        box.Status.ShouldBe(BranchBoxStatus.Active);
        box.BootstrapFailureCode.ShouldBeNull();

        (await GetAuthorizationAsync(boxId)).ConsumedAt.ShouldNotBeNull();

        var successes = (await GetActivationAuditAsync(boxId)).Where(x => x.IsSuccessful).ToList();
        successes.Count.ShouldBe(1);
        successes[0].ActorSide.ShouldBe(hostWins ? BranchBoxActorSide.Host : BranchBoxActorSide.Machine);
    }

    /* ========================================
     * KURULUM
     * ======================================== */

    /// <summary>Kiracıda kayıtlı kutu, onay ve host kullanıcısının hazırladığı paket.</summary>
    private async Task<(Guid BoxId, string Credential)> PrepareSyncingBoxAsync()
    {
        Guid boxId = default;
        string credential = null!;

        await InTenantAsync(async () =>
        {
            var box = await _boxManager.CreateAsync(_branchId, "Kutu");
            var token = await _boxManager.IssueEnrollmentTokenAsync(box.Id);
            (_, credential) = await _boxManager.EnrollAsync(box.Id, token);
            boxId = box.Id;
            return true;
        });

        using (_currentTenant.Change(_tenantId))
        {
            await ApproveCutoverAsync(_branchId, boxId);
            await CreateSaleEnabledProductAsync(_branchId);
        }

        // Paketi host kullanıcısı hazırlar (kiracı talebi yok); kutu kiracıdadır.
        using (GetRequiredService<ICurrentPrincipalAccessor>().Change(HostPrincipal()))
        {
            await WithUnitOfWorkAsync(() => _builder.BuildAsync(boxId));
        }

        return (boxId, credential);
    }

    /// <summary>Host kullanıcısının oturumu: kullanıcı kimliği var, kiracı talebi yok.</summary>
    private ClaimsPrincipal HostPrincipal() =>
        new(new ClaimsIdentity(new[] { new Claim(AbpClaimTypes.UserId, _hostUserId.ToString()) }, "host"));

    private async Task<Guid> PrepareReadyBoxAsync()
    {
        var (boxId, credential) = await PrepareSyncingBoxAsync();
        await GetManifestAsync(boxId, credential);
        await InTenantAsync(async () => await _boxManager.MarkBootstrapReadyAsync(boxId));

        return boxId;
    }

    private async Task<BranchBootstrapManifestDto> GetManifestAsync(Guid boxId, string credential)
    {
        var manifest = await AsBoxAsync(() =>
            _appService.GetManifestAsync(new BootstrapPackageRequestDto { BoxId = boxId, Credential = credential }));
        (await GetBoxAsync(boxId)).Status.ShouldBe(BranchBoxStatus.Syncing);

        return manifest;
    }

    private static BootstrapCompletionDto Completion(
        Guid boxId,
        string credential,
        BranchBootstrapManifestDto manifest) =>
        new()
        {
            BoxId = boxId,
            Credential = credential,
            PackageId = manifest.PackageId,
            IsIdentityComplete = true,
            IsCatalogComplete = true,
            Sections = manifest.Sections
                .Select(s => new BootstrapSectionReportDto { Name = s.Name, AppliedRecordCount = s.RecordCount })
                .ToList()
        };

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

    private Task<BranchBoxCutoverAuthorization> GetAuthorizationAsync(Guid boxId) =>
        InTenantAsync(async () => (await GetRequiredService<IRepository<BranchBoxCutoverAuthorization, Guid>>()
            .GetListAsync(x => x.BranchBoxId == boxId)).Single());

    private Task<System.Collections.Generic.List<BranchBoxLifecycleAuditLog>> GetActivationAuditAsync(Guid boxId) =>
        InTenantAsync(() => GetRequiredService<IRepository<BranchBoxLifecycleAuditLog, Guid>>()
            .GetListAsync(x => x.BranchBoxId == boxId && x.Operation == BranchBoxLifecycleOperation.Activate));

    private Task<bool> IsCutoverLockedAsync() =>
        InTenantAsync(() => GetRequiredService<BranchOperationStateManager>().IsCutoverLockedAsync(_branchId));

    private async Task InNewUnitOfWorkAsync(Func<Task> action)
    {
        using var uow = GetRequiredService<IUnitOfWorkManager>().Begin(requiresNew: true, isTransactional: false);
        await action();
        await uow.CompleteAsync();
    }

    /// <summary>Kutunun isteği: kiracı adresinden çözülür, kullanıcı oturumu yoktur.</summary>
    private async Task<T> AsBoxAsync<T>(Func<Task<T>> action)
    {
        using (_currentTenant.Change(_tenantId))
        {
            return await WithResultAsync(action);
        }
    }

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
