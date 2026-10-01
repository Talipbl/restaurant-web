using Microsoft.Extensions.Options;
using Restaurant.Devices.ChannelHealth;
using Restaurant.Devices.Dtos;
using Restaurant.Devices.Entities;
using Restaurant.Devices.Rollout;
using Restaurant.Devices.Services;
using Restaurant.Shared.Organizations;
using Shouldly;
using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Volo.Abp.Content;
using Volo.Abp.Data;
using Volo.Abp.Domain.Repositories;
using Volo.Abp.MultiTenancy;
using Volo.Abp.SettingManagement;
using Xunit;

namespace Restaurant.Devices.Tests.ApplicationServices;

/// <summary>
/// bkz. REST-331 Faz 2 - kutunun çağırdığı rollout uçları: hedef çekme, paket indirme, rapor.
/// Kimlik kapısı ve kiracı bağlamı ancak uçtan çağrılınca sınanır.
/// </summary>
public class BranchBoxRolloutAgent_Tests : DevicesIntegrationTestBase
{
    private readonly IBranchBoxRolloutAgentAppService _agent;
    private readonly IBranchBoxAppService _boxAppService;
    private readonly IHostBranchBoxAppService _hostBoxAppService;
    private readonly IHostBranchBoxReleaseAppService _releaseAppService;
    private readonly IHostBranchBoxRolloutAppService _rolloutAppService;
    private readonly ISettingManager _settingManager;
    private readonly ICurrentTenant _currentTenant;
    private readonly TestReleasePackages _packages;

    public BranchBoxRolloutAgent_Tests()
    {
        _agent = GetRequiredService<IBranchBoxRolloutAgentAppService>();
        _boxAppService = GetRequiredService<IBranchBoxAppService>();
        _hostBoxAppService = GetRequiredService<IHostBranchBoxAppService>();
        _releaseAppService = GetRequiredService<IHostBranchBoxReleaseAppService>();
        _rolloutAppService = GetRequiredService<IHostBranchBoxRolloutAppService>();
        _settingManager = GetRequiredService<ISettingManager>();
        _currentTenant = GetRequiredService<ICurrentTenant>();
        _packages = new TestReleasePackages(
            GetRequiredService<IOptions<BranchBoxReleaseOptions>>().Value.SigningKeysPath!);
    }

    /// <summary>Kanal varsayılan kapalı: atanmış hedef bile kutuya verilmez (geri alma yolu).</summary>
    [Fact]
    public async Task Disabled_Channel_Should_Not_Deliver_Target_Or_Package()
    {
        var box = await CreateBoxAsync();
        var release = await UploadAsync("2.1.0");
        await AssignAsync(box.Id, release.Id);

        var state = await PullAsync(box);

        state.Accepted.ShouldBeTrue();
        state.IsEnabled.ShouldBeFalse();
        state.HasTarget.ShouldBeFalse();
        (await DownloadAsync(box, release.Id)).ShouldBeNull();
    }

    [Fact]
    public async Task Enabled_Channel_Should_Deliver_Target_Window_And_Record_Served_Target()
    {
        var box = await CreateBoxAsync();
        var release = await UploadAsync("2.1.0");
        await EnableAsync(box.TenantId);
        await AssignAsync(box.Id, release.Id);

        var state = await PullAsync(box);

        state.IsEnabled.ShouldBeTrue();
        state.HasTarget.ShouldBeTrue();
        state.Sequence.ShouldBe(1);
        state.TargetVersion.ShouldBe("2.1.0");
        state.PackageSha256.ShouldBe(release.PackageSha256);
        state.SigningKeyId.ShouldBe(TestReleasePackages.KeyId);
        state.MaintenanceWindowStart.ShouldBe("03:00");
        state.MaintenanceWindowEnd.ShouldBe("05:00");
        state.ExpiresAt.ShouldBe(state.ServerTime + BranchBoxRolloutConsts.DesiredStateValidity);

        var health = await ReadChannelHealthAsync(box.Id);
        health.ServedTargetVersion.ShouldBe("2.1.0");
    }

    [Fact]
    public async Task Wrong_Credential_Should_Not_Be_Accepted()
    {
        var box = await CreateBoxAsync();
        await EnableAsync(box.TenantId);

        var state = await InTenantAsync(box.TenantId, () => _agent.GetDesiredStateAsync(new BranchBoxDesiredStateRequestDto
        {
            BoxId = box.Id,
            Credential = "yanlış",
            ProtocolVersion = BranchBoxRolloutConsts.DesiredStateProtocolVersion
        }));

        state.Accepted.ShouldBeFalse();
        state.HasTarget.ShouldBeFalse();
    }

    /// <summary>Kutu yalnız kendisine ATANMIŞ sürümün paketini indirebilir.</summary>
    [Fact]
    public async Task Package_Should_Only_Be_Served_For_Assigned_Release()
    {
        var box = await CreateBoxAsync();
        var assigned = await UploadAsync("2.1.0");
        var other = await UploadAsync("2.2.0");
        await EnableAsync(box.TenantId);
        await AssignAsync(box.Id, assigned.Id);

        var content = await DownloadAsync(box, assigned.Id);
        content.ShouldNotBeNull();
        await using (var stream = content.GetStream())
        {
            stream.CanSeek.ShouldBeTrue(); // aralık isteği (kaldığı yerden devam) için şart
            using var buffer = new MemoryStream();
            await stream.CopyToAsync(buffer);
            Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(buffer.ToArray()))
                .ToLowerInvariant().ShouldBe(assigned.PackageSha256);
        }

        (await DownloadAsync(box, other.Id)).ShouldBeNull();
        (await DownloadAsync(box with { Credential = "yanlış" }, assigned.Id)).ShouldBeNull();
    }

    /// <summary>Geri çekilmiş hedefin geç gelen raporu kaydedilmez; güncel raporun sonucu denetime girer.</summary>
    [Fact]
    public async Task Report_Should_Apply_Only_To_Current_Sequence_And_Audit_Outcome()
    {
        var box = await CreateBoxAsync();
        var first = await UploadAsync("2.1.0");
        var second = await UploadAsync("2.2.0");
        await EnableAsync(box.TenantId);
        await AssignAsync(box.Id, first.Id);
        await AssignAsync(box.Id, second.Id);

        (await ReportAsync(box, 1, BranchBoxSoftwareUpdateState.Failed, "x")).Recorded.ShouldBeFalse();

        var accepted = await ReportAsync(box, 2, BranchBoxSoftwareUpdateState.Healthy);
        accepted.Accepted.ShouldBeTrue();
        accepted.Recorded.ShouldBeTrue();

        var desired = await WithUowAsync(() => _rolloutAppService.GetBoxDesiredStateAsync(box.Id));
        desired!.ReportedState.ShouldBe(BranchBoxSoftwareUpdateState.Healthy);

        var audit = await WithUowAsync(() => _rolloutAppService.GetAuditLogsAsync(
            new GetBranchBoxRolloutAuditLogsDto { BranchBoxId = box.Id }));
        audit.Items.ShouldContain(x => x.Operation == BranchBoxRolloutOperation.BoxOutcomeReported &&
                                       x.Detail!.Contains("Healthy"));
    }

    /// <summary>Kabul kriteri 6 uçtan uca: canary kutusunun geri alma raporu planı durdurur.</summary>
    [Fact]
    public async Task Rolled_Back_Report_Should_Halt_Plan()
    {
        var box = await CreateBoxAsync();
        var release = await UploadAsync("2.1.0");
        await EnableAsync(box.TenantId);
        await WithUowAsync(() => _rolloutAppService.SetBoxRingAsync(box.Id, new SetBranchBoxRingDto { Ring = BranchBoxRing.Canary }));
        var plan = await WithUowAsync(() => _rolloutAppService.CreateAsync(new CreateBranchBoxRolloutPlanDto
        {
            Name = "Canary",
            ReleaseId = release.Id,
            FailureThresholdPercent = 50
        }));
        await WithUowAsync(() => _rolloutAppService.StartAsync(plan.Id));

        var state = await PullAsync(box);
        state.HasTarget.ShouldBeTrue();

        await ReportAsync(box, state.Sequence, BranchBoxSoftwareUpdateState.RolledBack, "Updater:HealthCheckFailed");

        (await WithUowAsync(() => _rolloutAppService.GetAsync(plan.Id))).Status.ShouldBe(BranchBoxRolloutStatus.Halted);
    }

    /// <summary>
    /// bkz. REST-331 Faz 5 - asgari güvenli sürümün altındaki kutu hedef çekerken güvenlik hedefini
    /// alır (pencere beklenmez) ve uyum raporunda görünür; senkron kesilmez.
    /// </summary>
    [Fact]
    public async Task Box_Below_Minimum_Should_Receive_Security_Target_On_Pull()
    {
        var box = await CreateBoxAsync("2.0.0");
        await EnableAsync(box.TenantId);
        var release = await UploadAsync("2.1.0");

        var compliance = await WithUowAsync(() => _rolloutAppService.GetComplianceAsync());
        compliance.MinimumSafeVersion.ShouldBeNull();

        await WithUowAsync(() => _releaseAppService.SetSecurityRequiredAsync(release.Id,
            new SetBranchBoxReleaseSecurityDto { IsSecurityRequired = true, Reason = "CVE" }));

        var state = await PullAsync(box);
        state.HasTarget.ShouldBeTrue();
        state.TargetVersion.ShouldBe("2.1.0");
        state.IsSecurityRequired.ShouldBeTrue();

        compliance = await WithUowAsync(() => _rolloutAppService.GetComplianceAsync());
        compliance.MinimumSafeVersion.ShouldBe("2.1.0");
        var item = compliance.Boxes.ShouldHaveSingleItem();
        item.BranchBoxId.ShouldBe(box.Id);
        item.CanSelfUpdate.ShouldBeTrue();
        item.TargetSource.ShouldBe(BranchBoxDesiredStateSource.Security);
    }

    /* ========================================
     * YARDIMCILAR
     * ======================================== */

    private sealed record TestBox(Guid Id, Guid TenantId, string Credential);

    private async Task<TestBox> CreateBoxAsync(string version = "2.0.0")
    {
        var tenantId = Guid.NewGuid();
        return await InTenantAsync(tenantId, async () =>
        {
            var box = await _hostBoxAppService.CreateAsync(new HostCreateBranchBoxDto
            {
                TenantId = tenantId,
                OrganizationUnitId = Guid.NewGuid(),
                Name = "Kutu"
            });
            var token = await _hostBoxAppService.IssueEnrollmentTokenAsync(box.Id);
            var enrolled = await _boxAppService.EnrollAsync(new EnrollBranchBoxDto
            {
                BoxId = box.Id,
                EnrollmentToken = token.Secret
            });
            await _boxAppService.HeartbeatAsync(new BranchBoxHeartbeatDto
            {
                BoxId = box.Id,
                Credential = enrolled.Credential,
                Version = version,
                BoxTime = DateTime.UtcNow,

                // Kutu yazılım kanalını bildiriyor: kendini güncelleyebilir (REST-331 Faz 5).
                ProtocolVersion = BranchBoxChannelHealthConsts.HeartbeatProtocolVersion,
                Channels = new System.Collections.Generic.List<BranchBoxChannelReport>
                {
                    new() { Channel = BranchBoxChannel.SoftwareRollout, CapabilityVersion = 1, AppliedVersion = version }
                }
            });

            return new TestBox(box.Id, tenantId, enrolled.Credential);
        });
    }

    private async Task<BranchBoxReleaseDto> UploadAsync(string version)
    {
        var package = await _packages.BuildAsync(version);
        return await WithUowAsync(() => _releaseAppService.UploadAsync(new UploadBranchBoxReleaseDto
        {
            Package = new RemoteStreamContent(new MemoryStream(package), "branchbox.zip", "application/zip")
        }));
    }

    private Task AssignAsync(Guid boxId, Guid releaseId) =>
        WithUowAsync(() => _rolloutAppService.AssignToBoxAsync(boxId, new AssignBranchBoxReleaseDto
        {
            ReleaseId = releaseId,
            Reason = "test"
        }));

    private Task EnableAsync(Guid tenantId) =>
        _settingManager.SetForTenantAsync(tenantId, DevicesSettings.RolloutEnabled, "true");

    private Task<BranchBoxDesiredStateResponseDto> PullAsync(TestBox box) =>
        InTenantAsync(box.TenantId, () => _agent.GetDesiredStateAsync(new BranchBoxDesiredStateRequestDto
        {
            BoxId = box.Id,
            Credential = box.Credential,
            ProtocolVersion = BranchBoxRolloutConsts.DesiredStateProtocolVersion
        }));

    private Task<IRemoteStreamContent?> DownloadAsync(TestBox box, Guid releaseId) =>
        InTenantAsync(box.TenantId, () => _agent.GetPackageAsync(box.Id, box.Credential, releaseId));

    private Task<BranchBoxSoftwareUpdateReportResultDto> ReportAsync(
        TestBox box, long sequence, BranchBoxSoftwareUpdateState state, string? errorCode = null) =>
        InTenantAsync(box.TenantId, () => _agent.ReportAsync(new BranchBoxSoftwareUpdateReportDto
        {
            BoxId = box.Id,
            Credential = box.Credential,
            Sequence = sequence,
            State = state,
            ErrorCode = errorCode
        }));

    private Task<BranchBoxChannelHealth> ReadChannelHealthAsync(Guid boxId) =>
        WithUowAsync(async () =>
        {
            var dataFilter = GetRequiredService<IDataFilter>();
            using (dataFilter.Disable<IMultiTenant>())
            using (dataFilter.Disable<IMultiOrganizationUnit>())
            {
                return await GetRequiredService<IRepository<BranchBoxChannelHealth, Guid>>()
                    .SingleAsync(x => x.BranchBoxId == boxId && x.Channel == BranchBoxChannel.SoftwareRollout);
            }
        });

    private async Task<T> InTenantAsync<T>(Guid tenantId, Func<Task<T>> action)
    {
        using (_currentTenant.Change(tenantId))
        {
            return await WithUowAsync(action);
        }
    }

    private async Task<T> WithUowAsync<T>(Func<Task<T>> action)
    {
        T result = default!;
        await WithUnitOfWorkAsync(async () => result = await action());
        return result;
    }

    private Task WithUowAsync(Func<Task> action) => WithUnitOfWorkAsync(action);
}
