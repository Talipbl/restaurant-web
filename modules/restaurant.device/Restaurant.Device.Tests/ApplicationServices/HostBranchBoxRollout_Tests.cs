using Microsoft.Extensions.Options;
using Restaurant.Devices.Dtos;
using Restaurant.Devices.Entities;
using Restaurant.Devices.Packaging;
using Restaurant.Devices.Rollout;
using Restaurant.Devices.Services;
using Shouldly;
using System;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Security.Cryptography;
using System.Text.Json;
using System.Threading.Tasks;
using Volo.Abp;
using Volo.Abp.BlobStoring;
using Volo.Abp.Content;
using Volo.Abp.Domain.Repositories;
using Xunit;

namespace Restaurant.Devices.Tests.ApplicationServices;

/// <summary>
/// bkz. REST-331 - paket yükleme ve plan uçları. Paket GERÇEK RSA-PSS imzasıyla üretilir:
/// doğrulama updater'la aynı koddan geçtiği için sahte bir doğrulayıcıyla yazılmış test tam da
/// kırılabilecek yeri (imza, payload hash'i) atlardı.
/// </summary>
public class HostBranchBoxRollout_Tests : DevicesIntegrationTestBase
{
    private readonly IHostBranchBoxReleaseAppService _releaseAppService;
    private readonly IHostBranchBoxRolloutAppService _rolloutAppService;
    private readonly IBlobContainer<BranchBoxReleaseContainer> _blobContainer;
    private readonly TestReleasePackages _packages;

    public HostBranchBoxRollout_Tests()
    {
        _releaseAppService = GetRequiredService<IHostBranchBoxReleaseAppService>();
        _rolloutAppService = GetRequiredService<IHostBranchBoxRolloutAppService>();
        _blobContainer = GetRequiredService<IBlobContainer<BranchBoxReleaseContainer>>();

        _packages = new TestReleasePackages(
            GetRequiredService<IOptions<BranchBoxReleaseOptions>>().Value.SigningKeysPath!);
    }

    [Fact]
    public async Task Valid_Package_Should_Register_Release_From_Signed_Manifest_And_Store_Blob()
    {
        var package = await _packages.BuildAsync("2.1.0");

        var release = await UploadAsync(package, isSecurityRequired: true);

        release.Version.ShouldBe("2.1.0");
        release.RuntimeIdentifier.ShouldBe("win-x64");
        release.MinimumCurrentVersion.ShouldBe("2.0.0");
        release.SigningKeyId.ShouldBe(TestReleasePackages.KeyId);
        release.IsSecurityRequired.ShouldBeTrue();
        release.Status.ShouldBe(BranchBoxReleaseStatus.Available);
        release.PackageSizeBytes.ShouldBe(package.Length);
        release.PackageSha256.ShouldBe(Convert.ToHexString(SHA256.HashData(package)).ToLowerInvariant());

        var stored = await WithUowAsync(() => GetRequiredService<IRepository<BranchBoxRelease, Guid>>().GetAsync(release.Id));
        (await _blobContainer.GetAllBytesAsync(stored.BlobName)).ShouldBe(package);
    }

    /// <summary>Payload imzadan SONRA değiştirilmiş: manifest geçerli, özet tutmuyor.</summary>
    [Fact]
    public async Task Tampered_Payload_Should_Be_Rejected_Without_Registering()
    {
        var package = await _packages.BuildAsync("2.2.0", tamperPayload: true);

        var exception = await Should.ThrowAsync<BusinessException>(() => UploadAsync(package));

        exception.Code.ShouldBe(DevicesErrorCodes.RolloutInvalidPackage);
        (await _releaseAppService.GetListAsync()).ShouldBeEmpty();
    }

    [Fact]
    public async Task Package_Signed_With_Unknown_Key_Should_Be_Rejected()
    {
        using var otherKey = RSA.Create(2048);
        var package = await _packages.BuildAsync("2.3.0", signer: otherKey);

        var exception = await Should.ThrowAsync<BusinessException>(() => UploadAsync(package));

        exception.Code.ShouldBe(DevicesErrorCodes.RolloutInvalidPackage);
    }

    [Fact]
    public async Task Same_Version_Should_Not_Be_Uploaded_Twice()
    {
        await UploadAsync(await _packages.BuildAsync("2.4.0"));

        var exception = await Should.ThrowAsync<BusinessException>(async () =>
            await UploadAsync(await _packages.BuildAsync("2.4.0")));

        exception.Code.ShouldBe(DevicesErrorCodes.RolloutReleaseVersionExists);
    }

    /// <summary>Plan uçları uçtan çağrılır: Mapster eşlemesi (ilerleme kaydı dâhil) ancak böyle sınanır.</summary>
    [Fact]
    public async Task Plan_Lifecycle_Should_Report_Progress_And_Audit()
    {
        var release = await UploadAsync(await _packages.BuildAsync("3.0.0", minimumCurrentVersion: null));

        var plan = await WithUowAsync(() => _rolloutAppService.CreateAsync(new CreateBranchBoxRolloutPlanDto
        {
            Name = "Ekim sürümü",
            ReleaseId = release.Id,
            FailureThresholdPercent = 25
        }));
        plan.Status.ShouldBe(BranchBoxRolloutStatus.Draft);
        plan.TargetVersion.ShouldBe("3.0.0");

        var started = await WithUowAsync(() => _rolloutAppService.StartAsync(plan.Id));
        started.Status.ShouldBe(BranchBoxRolloutStatus.Running);
        started.CurrentRing.ShouldBe(BranchBoxRing.Canary);
        started.Progress.ShouldNotBeNull();
        started.Progress.LastMaterialization.ShouldNotBeNull();

        var paused = await WithUowAsync(() => _rolloutAppService.PauseAsync(plan.Id, new PauseBranchBoxRolloutDto()));
        paused.Status.ShouldBe(BranchBoxRolloutStatus.Paused);

        var audit = await WithUowAsync(() => _rolloutAppService.GetAuditLogsAsync(
            new GetBranchBoxRolloutAuditLogsDto { RolloutPlanId = plan.Id }));
        audit.Items.Select(x => x.Operation).ShouldBe(new[]
        {
            BranchBoxRolloutOperation.PlanPaused,
            BranchBoxRolloutOperation.PlanStarted,
            BranchBoxRolloutOperation.PlanCreated
        });
    }

    /* ========================================
     * YARDIMCILAR
     * ======================================== */

    private Task<BranchBoxReleaseDto> UploadAsync(byte[] package, bool isSecurityRequired = false) =>
        WithUowAsync(() => _releaseAppService.UploadAsync(new UploadBranchBoxReleaseDto
        {
            Package = new RemoteStreamContent(new MemoryStream(package), "branchbox.zip", "application/zip"),
            IsSecurityRequired = isSecurityRequired
        }));

    private async Task<T> WithUowAsync<T>(Func<Task<T>> action)
    {
        T result = default!;
        await WithUnitOfWorkAsync(async () => result = await action());
        return result;
    }
}
