using Restaurant.Devices;
using Restaurant.Devices.Entities;
using Restaurant.Devices.Enums;
using Restaurant.Devices.Services;
using Restaurant.Sync.Bootstrap;
using Restaurant.Sync.Dtos;
using Restaurant.Sync.Services;
using Shouldly;
using System;
using System.Linq;
using System.Threading.Tasks;
using Volo.Abp;
using Volo.Abp.Domain.Repositories;
using Volo.Abp.SettingManagement;
using Xunit;

namespace Restaurant.Sync.Tests.Bootstrap;

/// <summary>
/// bkz. REST-319 - Ready kapısı: kutunun "paketi uyguladım" raporu manifestle ve kapsam kayıt
/// defteriyle karşılaştırılır. Kutunun "hazırım" demesi tek başına hiçbir şey ifade etmez.
/// </summary>
public class BootstrapReadyGate_Tests : SyncIntegrationTestBase
{
    private readonly IBranchBootstrapAppService _appService;
    private readonly BranchBoxManager _boxManager;
    private readonly BranchBootstrapPackageBuilder _builder;
    private readonly IRepository<BranchBox, Guid> _boxRepository;

    public BootstrapReadyGate_Tests()
    {
        _appService = GetRequiredService<IBranchBootstrapAppService>();
        _boxManager = GetRequiredService<BranchBoxManager>();
        _builder = GetRequiredService<BranchBootstrapPackageBuilder>();
        _boxRepository = GetRequiredService<IRepository<BranchBox, Guid>>();
    }

    /// <summary>Kutu paketi ilk kez istediğinde aktarım başlamıştır: Enrolled → Syncing.</summary>
    [Fact]
    public async Task Fetching_the_manifest_should_start_the_bootstrap()
    {
        var (boxId, credential) = await PrepareEnrolledBoxWithPackageAsync();

        await WithUnitOfWorkAsync(() => _appService.GetManifestAsync(Request(boxId, credential)));

        await WithUnitOfWorkAsync(async () =>
            (await _boxRepository.GetAsync(boxId)).Status.ShouldBe(BranchBoxStatus.Syncing));
    }

    /// <summary>
    /// Kimlik kanalı bitmeden kutu Ready olamaz: kullanıcı, rol, izin ve PIN pakete girmiyor
    /// (karar b), ama kutuya ulaşmaları zorunlu.
    /// </summary>
    [Fact]
    public async Task Incomplete_identity_channel_should_fail_the_box()
    {
        var (boxId, credential) = await PrepareSyncingBoxAsync();
        var manifest = await GetManifestAsync(boxId, credential);

        var result = await CompleteAsync(boxId, credential, manifest, identityComplete: false);

        result.IsReady.ShouldBeFalse();
        result.FailureCode.ShouldBe(SyncErrorCodes.BootstrapIdentityIncomplete);
        await StatusShouldBeAsync(boxId, BranchBoxStatus.Failed);
    }

    [Fact]
    public async Task Incomplete_catalog_channel_should_fail_the_box()
    {
        var (boxId, credential) = await PrepareSyncingBoxAsync();
        var manifest = await GetManifestAsync(boxId, credential);

        var result = await CompleteAsync(
            boxId, credential, manifest, identityComplete: true, catalogComplete: false);

        result.IsReady.ShouldBeFalse();
        result.FailureCode.ShouldBe(SyncErrorCodes.BootstrapCatalogIncomplete);
        await StatusShouldBeAsync(boxId, BranchBoxStatus.Failed);
    }

    /// <summary>Kabul kriteri 10: sayılar tutmadan Ready verilmez.</summary>
    [Fact]
    public async Task Record_count_mismatch_should_fail_the_box()
    {
        var (boxId, credential) = await PrepareSyncingBoxAsync();
        var manifest = await GetManifestAsync(boxId, credential);

        var input = Completion(boxId, credential, manifest, identityComplete: true);
        input.Sections.First().AppliedRecordCount += 1;

        var result = await WithResultAsync(() => _appService.CompleteAsync(input));

        result.FailureCode.ShouldBe(SyncErrorCodes.BootstrapRecordCountMismatch);
        await StatusShouldBeAsync(boxId, BranchBoxStatus.Failed);
    }

    /// <summary>
    /// Registry'nin zorunlu saydığı her bölüm pakette olmalı. Tanımı henüz yazılmamış bölüm de
    /// buraya düşer: yarım bir kutu Ready olamaz. Beklenen eksik küme registry'den HESAPLANIYOR —
    /// bütün bölümlerin tanımı tamamlandığında küme boşalır ve test yine doğru kalır.
    /// </summary>
    [Fact]
    public async Task Every_required_registry_section_must_be_in_the_package()
    {
        var (boxId, credential) = await PrepareSyncingBoxAsync();
        var manifest = await GetManifestAsync(boxId, credential);

        var expectedMissing = new BootstrapSectionRegistry().Sections
            .Where(s => s.IsRequired)
            .Select(s => s.Name)
            .Where(name => manifest.Sections.All(x => x.Name != name))
            .ToList();

        var result = await CompleteAsync(boxId, credential, manifest, identityComplete: true);

        result.MissingSections.ShouldBe(expectedMissing);

        if (expectedMissing.Count > 0)
        {
            result.IsReady.ShouldBeFalse();
            result.FailureCode.ShouldBe(SyncErrorCodes.BootstrapRequiredSectionMissing);
        }
    }

    /// <summary>Başka paketin raporu kabul edilmez; eski bir koşu yeni paketi Ready yapamaz.</summary>
    [Fact]
    public async Task Report_for_another_package_must_be_rejected()
    {
        var (boxId, credential) = await PrepareSyncingBoxAsync();
        var manifest = await GetManifestAsync(boxId, credential);

        var input = Completion(boxId, credential, manifest, identityComplete: true);
        input.PackageId = Guid.NewGuid();

        await WithUnitOfWorkAsync(async () =>
            (await Should.ThrowAsync<BusinessException>(() => _appService.CompleteAsync(input)))
                .Code.ShouldBe(SyncErrorCodes.BootstrapPackageNotAvailable));
    }

    /// <summary>
    /// Yazma otoritesi kutuya geçtiği anda cutover kilidi kalkar — aynı işlemde. Kilit kalsaydı
    /// bulut replay'i dâhil şubeye hiçbir yazım geçmezdi.
    /// </summary>
    [Fact]
    public async Task Activation_should_release_the_cutover_lock()
    {
        var (boxId, credential) = await PrepareSyncingBoxAsync();
        await GetManifestAsync(boxId, credential);

        Guid organizationUnitId = default;
        await WithUnitOfWorkAsync(async () => organizationUnitId = (await _boxRepository.GetAsync(boxId)).OrganizationUnitId);

        var lockManager = GetRequiredService<Restaurant.Shared.Organizations.BranchOperationStateManager>();
        await WithUnitOfWorkAsync(async () => (await lockManager.IsCutoverLockedAsync(organizationUnitId)).ShouldBeTrue());

        // Kapıdan geçmeyi burada doğrudan domain üzerinden taklit ediyoruz: bütün bölüm tanımları
        // yazılana kadar gerçek bir rapor kapıyı geçemez (bkz. Every_required_registry_section...).
        await WithUnitOfWorkAsync(() => _boxManager.MarkBootstrapReadyAsync(boxId));
        await WithUnitOfWorkAsync(() => _boxManager.ActivateAsync(boxId));

        await WithUnitOfWorkAsync(async () =>
        {
            (await _boxRepository.GetAsync(boxId)).Status.ShouldBe(BranchBoxStatus.Active);
            (await lockManager.IsCutoverLockedAsync(organizationUnitId)).ShouldBeFalse();
        });
    }

    /* ========================================
     * KURULUM
     * ======================================== */

    private async Task<(Guid BoxId, string Credential)> PrepareEnrolledBoxWithPackageAsync()
    {
        await WithUnitOfWorkAsync(() => GetRequiredService<ISettingManager>()
            .SetForCurrentTenantAsync(DevicesSettings.RequireBootstrapBeforeActivation, "true"));

        Guid boxId = default;
        var organizationUnitId = Guid.NewGuid();
        string credential = null!;

        await WithUnitOfWorkAsync(async () =>
        {
            var box = await _boxManager.CreateAsync(organizationUnitId, "Kutu");
            var token = await _boxManager.IssueEnrollmentTokenAsync(box.Id);
            (_, credential) = await _boxManager.EnrollAsync(box.Id, token);
            boxId = box.Id;
        });

        // bkz. REST-322 - paket üretimi kiracı onayı olmadan çalışmaz.
        await ApproveCutoverAsync(organizationUnitId, boxId);

        await WithUnitOfWorkAsync(() => _builder.BuildAsync(boxId));

        return (boxId, credential);
    }

    private async Task<(Guid BoxId, string Credential)> PrepareSyncingBoxAsync()
    {
        var (boxId, credential) = await PrepareEnrolledBoxWithPackageAsync();
        await StatusShouldBeAsync(boxId, BranchBoxStatus.Enrolled);

        return (boxId, credential);
    }

    private async Task<BranchBootstrapManifestDto> GetManifestAsync(Guid boxId, string credential)
    {
        var manifest = await WithResultAsync(() => _appService.GetManifestAsync(Request(boxId, credential)));
        await StatusShouldBeAsync(boxId, BranchBoxStatus.Syncing);

        return manifest;
    }

    private Task<BootstrapCompletionResultDto> CompleteAsync(
        Guid boxId,
        string credential,
        BranchBootstrapManifestDto manifest,
        bool identityComplete,
        bool catalogComplete = true) =>
        WithResultAsync(() => _appService.CompleteAsync(
            Completion(boxId, credential, manifest, identityComplete, catalogComplete)));

    /// <summary>Kutunun manifesti eksiksiz uyguladığını söyleyen dürüst bir rapor.</summary>
    private static BootstrapCompletionDto Completion(
        Guid boxId,
        string credential,
        BranchBootstrapManifestDto manifest,
        bool identityComplete,
        bool catalogComplete = true) =>
        new()
        {
            BoxId = boxId,
            Credential = credential,
            PackageId = manifest.PackageId,
            IsIdentityComplete = identityComplete,
            IsCatalogComplete = catalogComplete,
            Sections = manifest.Sections
                .Select(s => new BootstrapSectionReportDto { Name = s.Name, AppliedRecordCount = s.RecordCount })
                .ToList()
        };

    private static BootstrapPackageRequestDto Request(Guid boxId, string credential) =>
        new() { BoxId = boxId, Credential = credential };

    private async Task StatusShouldBeAsync(Guid boxId, BranchBoxStatus expected)
    {
        await WithUnitOfWorkAsync(async () =>
            (await _boxRepository.GetAsync(boxId)).Status.ShouldBe(expected));
    }

    private async Task<T> WithResultAsync<T>(Func<Task<T>> action)
    {
        T result = default!;
        await WithUnitOfWorkAsync(async () => result = await action());

        return result;
    }
}
