using Restaurant.Devices;
using Restaurant.Devices.Entities;
using Restaurant.Devices.Enums;
using Restaurant.Devices.Services;
using Restaurant.Shared.Organizations;
using Restaurant.Sync.Bootstrap;
using Restaurant.Sync.Entities;
using Shouldly;
using System;
using System.Linq;
using System.Threading.Tasks;
using Volo.Abp;
using Volo.Abp.Domain.Repositories;
using Xunit;

namespace Restaurant.Sync.Tests.Bootstrap;

/// <summary>
/// bkz. REST-321 - yarıda kalan geçişten çıkış.
///
/// <para>
/// Korunan davranış tek cümle: <b>hazırlanmış ama tamamlanmamış bir geçişten tek işlemle
/// çıkılabilmeli ve şube yeniden satış yapabilmeli</b> (kabul kriteri 1). REST-319'da kilidi
/// kaldıran tek yol aktivasyondu; aktarım kalıcı olarak başarısız olursa ya da kiracı
/// vazgeçerse tek çıkış veritabanına elle müdahaleydi.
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

        // bkz. REST-322 - paket üretimi kiracı onayı olmadan çalışmaz.
        await ApproveCutoverAsync(organizationUnitId, boxId);

        return boxId;
    }
}
