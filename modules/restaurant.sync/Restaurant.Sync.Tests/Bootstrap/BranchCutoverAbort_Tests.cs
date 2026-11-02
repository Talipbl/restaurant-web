using Restaurant.Devices;
using Restaurant.Devices.Entities;
using Restaurant.Devices.Enums;
using Restaurant.Devices.Services;
using Restaurant.Shared.Organizations;
using Restaurant.Sync.Bootstrap;
using Restaurant.Sync.Dtos;
using Restaurant.Sync.Entities;
using Restaurant.Sync.Services;
using Shouldly;
using System;
using System.Linq;
using System.Threading.Tasks;
using Volo.Abp;
using Volo.Abp.Domain.Repositories;
using Xunit;

namespace Restaurant.Sync.Tests.Bootstrap;

/// <summary>
/// Yarıda kalan geçişten çıkış.
///
/// <para>
/// Korunan davranış: <b>hazırlanmış ama tamamlanmamış bir geçişten tek işlemle çıkılabilmeli ve
/// şube yeniden satış yapabilmeli</b>. Bu yol olmasaydı kilidi yalnız aktivasyon kaldırırdı.
/// </para>
/// </summary>
public class BranchCutoverAbort_Tests : SyncIntegrationTestBase
{
    private readonly BranchBootstrapPackageBuilder _builder;
    private readonly BranchCutoverAbortService _abortService;
    private readonly BranchBoxManager _boxManager;
    private readonly BranchOperationStateManager _branchOperationStateManager;
    private readonly IRepository<BranchBootstrapPackage, Guid> _packageRepository;
    private readonly IRepository<BranchBoxLifecycleAuditLog, Guid> _auditRepository;

    public BranchCutoverAbort_Tests()
    {
        _builder = GetRequiredService<BranchBootstrapPackageBuilder>();
        _abortService = GetRequiredService<BranchCutoverAbortService>();
        _boxManager = GetRequiredService<BranchBoxManager>();
        _branchOperationStateManager = GetRequiredService<BranchOperationStateManager>();
        _packageRepository = GetRequiredService<IRepository<BranchBootstrapPackage, Guid>>();
        _auditRepository = GetRequiredService<IRepository<BranchBoxLifecycleAuditLog, Guid>>();
    }

    /// <summary>Kabul kriteri 1.</summary>
    [Fact]
    public async Task Abort_should_release_the_lock_and_let_the_branch_sell_again()
    {
        var ouId = Guid.NewGuid();
        var boxId = await CreateEnrolledBoxAsync(ouId);

        await WithUnitOfWorkAsync(() => _builder.BuildAsync(boxId));

        await WithUnitOfWorkAsync(async () =>
            (await _branchOperationStateManager.IsCutoverLockedAsync(ouId)).ShouldBeTrue());

        await WithUnitOfWorkAsync(() => _abortService.AbortAsync(boxId, "aktarım kalıcı olarak başarısız"));

        await WithUnitOfWorkAsync(async () =>
        {
            (await _branchOperationStateManager.IsCutoverLockedAsync(ouId)).ShouldBeFalse();

            // Şube yeniden yazılabilir: guard artık itiraz etmiyor.
            await _branchOperationStateManager.EnsureBranchWritesAllowedAsync(ouId);
        });
    }

    /// <summary>Paket iptal sayılır; kutu bir sonraki turunda yeni manifest bekler.</summary>
    [Fact]
    public async Task Abort_should_expire_the_prepared_package()
    {
        var ouId = Guid.NewGuid();
        var boxId = await CreateEnrolledBoxAsync(ouId);

        await WithUnitOfWorkAsync(() => _builder.BuildAsync(boxId));
        await WithUnitOfWorkAsync(() => _abortService.AbortAsync(boxId, "kiracı vazgeçti"));

        await WithUnitOfWorkAsync(async () =>
        {
            var packages = await _packageRepository.GetListAsync(x => x.BranchBoxId == boxId);

            packages.ShouldAllBe(x => x.Status == BootstrapPackageStatus.Expired);
        });
    }

    /// <summary>Kabul kriteri 2: gerekçesiz iptal reddedilir.</summary>
    [Fact]
    public async Task Abort_without_a_reason_should_be_rejected()
    {
        var ouId = Guid.NewGuid();
        var boxId = await CreateEnrolledBoxAsync(ouId);

        await WithUnitOfWorkAsync(() => _builder.BuildAsync(boxId));

        await WithUnitOfWorkAsync(async () =>
        {
            var exception = await Should.ThrowAsync<BusinessException>(
                () => _abortService.AbortAsync(boxId, "  "));

            exception.Code.ShouldBe(DevicesErrorCodes.BranchBoxReasonRequired);
        });
    }

    /// <summary>
    /// Hazırlanmış geçiş yoksa iptal edilecek bir şey de yok. Geri alınmak istenen şey
    /// aktivasyonun kendisiyse yol acil iptaldir — ayrı izin, ayrı prosedür.
    /// </summary>
    [Fact]
    public async Task Abort_should_be_rejected_when_no_cutover_is_in_progress()
    {
        var ouId = Guid.NewGuid();
        var boxId = await CreateEnrolledBoxAsync(ouId);

        await WithUnitOfWorkAsync(async () =>
        {
            var exception = await Should.ThrowAsync<BusinessException>(
                () => _abortService.AbortAsync(boxId, "yanlış düğme"));

            exception.Code.ShouldBe(DevicesErrorCodes.BranchBoxNoCutoverInProgress);
        });
    }

    /// <summary>Kabul kriteri 8: reddedilen deneme de iz bırakır.</summary>
    [Fact]
    public async Task Abort_should_be_audited_including_rejections()
    {
        var ouId = Guid.NewGuid();
        var boxId = await CreateEnrolledBoxAsync(ouId);

        await WithUnitOfWorkAsync(async () =>
        {
            await Should.ThrowAsync<BusinessException>(
                () => _abortService.AbortAsync(boxId, "hazırlık yokken denendi"));
        });

        await WithUnitOfWorkAsync(() => _builder.BuildAsync(boxId));
        await WithUnitOfWorkAsync(() => _abortService.AbortAsync(boxId, "aktarım başarısız"));

        await WithUnitOfWorkAsync(async () =>
        {
            var logs = await _auditRepository.GetListAsync(x => x.BranchBoxId == boxId);

            logs.Count(x => x.Operation == BranchBoxLifecycleOperation.AbortCutover).ShouldBe(2);
            logs.ShouldContain(x => !x.IsSuccessful
                && x.FailureCode == DevicesErrorCodes.BranchBoxNoCutoverInProgress);
            logs.ShouldContain(x => x.IsSuccessful && x.Reason == "aktarım başarısız");
        });
    }

    /// <summary>
    /// İptal paketi geçersiz kıldığı için aktarımı süren ya da tamamlanmış kutu <c>Failed</c>'a düşer;
    /// öyle kalmasaydı Geçişi başlat ne paket hazırlayabilir ne aktive edebilirdi. <c>Failed</c>'dan
    /// Geçişi başlat yeni paket hazırlar.
    /// </summary>
    [Theory]
    [InlineData(BranchBoxStatus.Syncing)]
    [InlineData(BranchBoxStatus.Ready)]
    public async Task Should_Fail_Box_On_Abort_And_Let_Start_Cutover_Prepare_A_New_Package(BranchBoxStatus reached)
    {
        var ouId = Guid.NewGuid();
        var boxId = await CreateEnrolledBoxAsync(ouId);
        await CreateSaleEnabledProductAsync(ouId);

        var first = await WithResultAsync(() => _builder.BuildAsync(boxId));
        await WithUnitOfWorkAsync(async () =>
        {
            await _boxManager.BeginBootstrapAsync(boxId);
            if (reached == BranchBoxStatus.Ready)
            {
                await _boxManager.MarkBootstrapReadyAsync(boxId);
            }
        });

        await WithUnitOfWorkAsync(() => _abortService.AbortAsync(boxId, "kiracı vazgeçti"));

        var box = await WithResultAsync(() => GetRequiredService<IRepository<BranchBox, Guid>>().GetAsync(boxId));
        box.Status.ShouldBe(BranchBoxStatus.Failed);
        box.BootstrapFailureCode.ShouldBe(DevicesErrorCodes.BranchBoxCutoverAborted);

        var result = await WithResultAsync(() => GetRequiredService<IHostBranchBootstrapAppService>()
            .StartCutoverAsync(new StartCutoverDto { BoxId = boxId }));

        result.Step.ShouldBe(StartCutoverStep.PackagePrepared);
        result.PackageId.ShouldNotBe(first.Id);
        await WithUnitOfWorkAsync(async () =>
        {
            (await _packageRepository.GetAsync(result.PackageId!.Value)).Status.ShouldBe(BootstrapPackageStatus.Ready);
            (await _branchOperationStateManager.IsCutoverLockedAsync(ouId)).ShouldBeTrue();
        });
    }

    private async Task<T> WithResultAsync<T>(Func<Task<T>> action)
    {
        T result = default!;
        await WithUnitOfWorkAsync(async () => result = await action());

        return result;
    }

    private async Task<Guid> CreateEnrolledBoxAsync(Guid organizationUnitId)
    {
        Guid boxId = default;

        await WithUnitOfWorkAsync(async () =>
        {
            var box = await _boxManager.CreateAsync(organizationUnitId, "Kutu");
            var token = await _boxManager.IssueEnrollmentTokenAsync(box.Id);
            await _boxManager.EnrollAsync(box.Id, token);
            boxId = box.Id;
        });

        // Paket üretimi kiracı onayı olmadan çalışmaz.
        await ApproveCutoverAsync(organizationUnitId, boxId);

        return boxId;
    }
}
