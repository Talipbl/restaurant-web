using System.IO.Compression;
using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Restaurant.BranchBox.Cloud;
using Restaurant.BranchBox.Cloud.Rollout;
using Restaurant.Devices.Dtos;
using Restaurant.Devices.Identity;
using Restaurant.Devices.Packaging;
using Restaurant.Devices.Rollout;
using Shouldly;
using Xunit;

namespace Restaurant.BranchBox.Tests;

/// <summary>
/// bkz. REST-331 Faz 2 - kutunun yazılım hedefini hazırlama turu: çekme, kaldığı yerden indirme,
/// özet + imza + uyumluluk doğrulaması, agent isteği ve bir kez bildirim. Paket GERÇEK RSA-PSS
/// imzasıyla üretilir; doğrulama updater'la aynı koddan geçer.
/// </summary>
public sealed class BranchBoxRolloutService_Tests : IDisposable
{
    private const string KeyId = "release-test";

    private readonly string _root = Path.Combine(Path.GetTempPath(), "rest331-box-" + Guid.NewGuid().ToString("N"));
    private readonly RSA _signingKey = RSA.Create(2048);
    private readonly FakeRolloutClient _client = new();
    private readonly BranchBoxPaths _paths;
    private readonly FileBranchBoxRolloutStateStore _stateStore;
    private readonly BranchBoxRuntimeInfo _runtimeInfo = new();
    private readonly BranchBoxIdentity _identity = new()
    {
        BoxId = Guid.NewGuid(),
        TenantId = Guid.NewGuid(),
        OrganizationUnitId = Guid.NewGuid(),
        Credential = "kutu-sirri",
        ProvisionedAt = DateTime.UtcNow
    };

    public BranchBoxRolloutService_Tests()
    {
        _paths = new BranchBoxPaths(Options.Create(new BranchBoxCloudAgentOptions { IdentityDirectory = _root }));
        Directory.CreateDirectory(_paths.UpdateKeysDirectory);
        File.WriteAllText(Path.Combine(_paths.UpdateKeysDirectory, KeyId + ".pem"), _signingKey.ExportSubjectPublicKeyInfoPem());
        _stateStore = new FileBranchBoxRolloutStateStore(_paths, NullLogger<FileBranchBoxRolloutStateStore>.Instance);
    }

    [Fact]
    public async Task Disabled_Channel_Should_Stay_Idle_Without_Request()
    {
        _client.Response = Response(sequence: 0, enabled: false);

        (await RunAsync()).ShouldBe(BranchBoxRolloutRunStatus.Idle);

        File.Exists(RequestPath).ShouldBeFalse();
        (await _stateStore.ReadAsync()).IsEnabled.ShouldBeFalse();
    }

    /// <summary>Kabul kriteri 2 + 9: paket doğrulanır, istek bırakılır; aynı teslimat ikinci kez hazırlanmaz.</summary>
    [Fact]
    public async Task Target_Should_Be_Downloaded_Verified_And_Scheduled_Once()
    {
        await TargetAsync(sequence: 1, "2.0.0");

        (await RunAsync()).ShouldBe(BranchBoxRolloutRunStatus.Pending);
        (await RunAsync()).ShouldBe(BranchBoxRolloutRunStatus.Pending);

        _client.DownloadCount.ShouldBe(1);
        var request = await UpdateAgentFiles.ReadAsync<UpdateAgentRequest>(RequestPath);
        request.ShouldNotBeNull();
        request.Sequence.ShouldBe(1);
        request.TargetVersion.ShouldBe("2.0.0");
        request.MaintenanceWindowStart.ShouldBe("03:00");
        File.Exists(Path.Combine(PackagesDirectory, request.PackageFileName)).ShouldBeTrue();

        _client.Reports.Select(x => x.State).ShouldBe(new[]
        {
            BranchBoxSoftwareUpdateState.Downloading,
            BranchBoxSoftwareUpdateState.Validating,
            BranchBoxSoftwareUpdateState.Scheduled
        });
    }

    /// <summary>Kesilen indirme baştan değil, kaldığı yerden (aralık isteğiyle) sürer.</summary>
    [Fact]
    public async Task Interrupted_Download_Should_Resume_From_Offset()
    {
        var package = await TargetAsync(sequence: 1, "2.0.0");
        _client.FailAfterBytes = package.Length / 2;

        (await RunAsync()).ShouldBe(BranchBoxRolloutRunStatus.Failed);
        (await _stateStore.ReadAsync()).ErrorCode.ShouldBe(BranchBoxRolloutErrorCodes.DownloadFailed);

        _client.FailAfterBytes = null;
        (await RunAsync()).ShouldBe(BranchBoxRolloutRunStatus.Pending);

        _client.Offsets.ShouldBe(new long[] { 0, package.Length / 2 });
        File.Exists(RequestPath).ShouldBeTrue();
    }

    /// <summary>Sunucu aralığı karşılamazsa (tam dosya) eldeki parçanın arkasına eklenmez.</summary>
    [Fact]
    public async Task Server_Ignoring_Range_Should_Not_Corrupt_Package()
    {
        var package = await TargetAsync(sequence: 1, "2.0.0");
        _client.FailAfterBytes = package.Length / 2;
        await RunAsync();

        _client.FailAfterBytes = null;
        _client.SupportsRange = false;

        (await RunAsync()).ShouldBe(BranchBoxRolloutRunStatus.Pending);
        File.Exists(RequestPath).ShouldBeTrue();
    }

    [Fact]
    public async Task Hash_Mismatch_Should_Fail_And_Discard_Download()
    {
        await TargetAsync(sequence: 1, "2.0.0", packageSha256: new string('0', 64));

        (await RunAsync()).ShouldBe(BranchBoxRolloutRunStatus.Failed);

        (await _stateStore.ReadAsync()).ErrorCode.ShouldBe(BranchBoxRolloutErrorCodes.PackageHashMismatch);
        Directory.EnumerateFiles(PackagesDirectory).ShouldBeEmpty();
        File.Exists(RequestPath).ShouldBeFalse();
    }

    /// <summary>Başka anahtarla imzalanmış paket: kurulum isteği HİÇ yazılmaz, kutu engellenir.</summary>
    [Fact]
    public async Task Forged_Signature_Should_Block_Without_Request()
    {
        using var otherKey = RSA.Create(2048);
        await TargetAsync(sequence: 1, "2.0.0", signer: otherKey);

        (await RunAsync()).ShouldBe(BranchBoxRolloutRunStatus.Idle);

        var state = await _stateStore.ReadAsync();
        state.State.ShouldBe(BranchBoxSoftwareUpdateState.Blocked);
        state.ErrorCode.ShouldBe(BranchBoxRolloutErrorCodes.SignatureInvalid);
        File.Exists(RequestPath).ShouldBeFalse();
        _client.Reports.Last().State.ShouldBe(BranchBoxSoftwareUpdateState.Blocked);
    }

    [Fact]
    public async Task Unknown_Signing_Key_Should_Block()
    {
        await TargetAsync(sequence: 1, "2.0.0", keyId: "rotated-key");

        await RunAsync();

        (await _stateStore.ReadAsync()).ErrorCode.ShouldBe(BranchBoxRolloutErrorCodes.SigningKeyMissing);
    }

    /// <summary>Eski sürüme düşüş, bulut atamış olsa bile kutuda reddedilir.</summary>
    [Fact]
    public async Task Downgrade_Should_Be_Blocked_On_Box()
    {
        await TargetAsync(sequence: 1, "0.9.0");

        await RunAsync();

        var state = await _stateStore.ReadAsync();
        state.State.ShouldBe(BranchBoxSoftwareUpdateState.Blocked);
        state.ErrorCode.ShouldBe(BranchBoxRolloutErrorCodes.Incompatible);
    }

    /// <summary>Eski bir cevabın yeniden oynatılması kutuyu geri götüremez.</summary>
    [Fact]
    public async Task Older_Sequence_Should_Be_Ignored()
    {
        await TargetAsync(sequence: 5, "2.0.0");
        await RunAsync();

        await TargetAsync(sequence: 4, "3.0.0");
        (await RunAsync()).ShouldBe(BranchBoxRolloutRunStatus.Idle);

        var state = await _stateStore.ReadAsync();
        state.Sequence.ShouldBe(5);
        state.TargetVersion.ShouldBe("2.0.0");
        (await UpdateAgentFiles.ReadAsync<UpdateAgentRequest>(RequestPath))!.TargetVersion.ShouldBe("2.0.0");
    }

    /// <summary>Yeni teslimat eski isteği geri çeker ve eski paketi siler.</summary>
    [Fact]
    public async Task New_Delivery_Should_Replace_Request_And_Delete_Old_Package()
    {
        await TargetAsync(sequence: 1, "2.0.0");
        await RunAsync();

        await TargetAsync(sequence: 2, "2.1.0");
        await RunAsync();

        var request = await UpdateAgentFiles.ReadAsync<UpdateAgentRequest>(RequestPath);
        request!.Sequence.ShouldBe(2);
        request.TargetVersion.ShouldBe("2.1.0");
        Directory.EnumerateFiles(PackagesDirectory).Select(Path.GetFileName)
            .ShouldBe(new[] { request.PackageFileName });
    }

    [Fact]
    public async Task Cleared_Target_Should_Withdraw_Request()
    {
        await TargetAsync(sequence: 1, "2.0.0");
        await RunAsync();

        _client.Response = Response(sequence: 2, enabled: true);
        (await RunAsync()).ShouldBe(BranchBoxRolloutRunStatus.Idle);

        File.Exists(RequestPath).ShouldBeFalse();
        Directory.EnumerateFiles(PackagesDirectory).ShouldBeEmpty();
    }

    /// <summary>Hedef sürüm çalışıyorsa güncelleme sonuçlanmıştır: sağlıklı bildirilir, paket indirilmez.</summary>
    [Fact]
    public async Task Running_Target_Version_Should_Report_Healthy()
    {
        await TargetAsync(sequence: 1, _runtimeInfo.Version);

        (await RunAsync()).ShouldBe(BranchBoxRolloutRunStatus.Idle);

        _client.DownloadCount.ShouldBe(0);
        _client.Reports.Single().State.ShouldBe(BranchBoxSoftwareUpdateState.Healthy);
    }

    /// <summary>Agent'ın geri alma sonucu buluta ve heartbeat'e (müdahale gerekiyor) yansır.</summary>
    [Fact]
    public async Task Agent_Rollback_Should_Be_Reported_And_Surface_In_Heartbeat()
    {
        await TargetAsync(sequence: 1, "2.0.0");
        await RunAsync();

        await UpdateAgentFiles.WriteAtomicAsync(Path.Combine(_paths.RolloutDirectory, UpdateAgentFiles.StatusFileName),
            new UpdateAgentStatus
            {
                Sequence = 1,
                TargetVersion = "2.0.0",
                Outcome = UpdateAgentOutcome.RolledBack,
                ErrorCode = "Updater:HealthCheckFailed",
                UpdatedAt = DateTime.UtcNow
            });

        (await RunAsync()).ShouldBe(BranchBoxRolloutRunStatus.Idle);

        var report = _client.Reports.Last();
        report.State.ShouldBe(BranchBoxSoftwareUpdateState.RolledBack);
        report.ErrorCode.ShouldBe("Updater:HealthCheckFailed");

        var channel = await new SoftwareRolloutChannelContributor(_stateStore, _runtimeInfo, TimeProvider.System)
            .CollectAsync(CancellationToken.None);
        channel.ShouldNotBeNull();
        channel.CapabilityVersion.ShouldBe(1);
        channel.AppliedVersion.ShouldBe(_runtimeInfo.Version);
        channel.ErrorCode.ShouldBe("Updater:HealthCheckFailed");
        channel.DeadLetterCount.ShouldBe(1);
    }

    /// <summary>
    /// Hazırlanmış istek her başarılı çekişte tazelenir: aksi hâlde agent pencere gelmeden süresi
    /// dolmuş bir istek görür ve kurulumu hiç başlatmaz. Paket yeniden indirilmez.
    /// </summary>
    [Fact]
    public async Task Prepared_Request_Should_Be_Refreshed_On_Every_Pull()
    {
        await TargetAsync(sequence: 1, "2.0.0");
        await RunAsync();

        var later = DateTime.UtcNow.AddHours(30);
        _client.Response.ExpiresAt = later;
        _client.Response.MaintenanceWindowStart = "02:00";
        await RunAsync();

        var request = await UpdateAgentFiles.ReadAsync<UpdateAgentRequest>(RequestPath);
        request!.ExpiresAt.ShouldBe(later);
        request.MaintenanceWindowStart.ShouldBe("02:00");
        _client.DownloadCount.ShouldBe(1);
    }

    /// <summary>Açık kasa yüzünden ertelenen kurulum arıza değil, pencere beklemesidir; istek de tazelenir.</summary>
    [Fact]
    public async Task Agent_Deferral_Should_Be_Scheduled_And_Keep_Request_Fresh()
    {
        await TargetAsync(sequence: 1, "2.0.0");
        await RunAsync();
        await UpdateAgentFiles.WriteAtomicAsync(Path.Combine(_paths.RolloutDirectory, UpdateAgentFiles.StatusFileName),
            new UpdateAgentStatus
            {
                Sequence = 1,
                TargetVersion = "2.0.0",
                Outcome = UpdateAgentOutcome.Deferred,
                UpdatedAt = DateTime.UtcNow
            });

        var later = DateTime.UtcNow.AddHours(30);
        _client.Response.ExpiresAt = later;
        (await RunAsync()).ShouldBe(BranchBoxRolloutRunStatus.Pending);

        (await _stateStore.ReadAsync()).State.ShouldBe(BranchBoxSoftwareUpdateState.Scheduled);
        (await UpdateAgentFiles.ReadAsync<UpdateAgentRequest>(RequestPath))!.ExpiresAt.ShouldBe(later);
    }

    [Fact]
    public async Task Box_Without_Any_Pull_Should_Not_Report_Channel()
    {
        (await new SoftwareRolloutChannelContributor(_stateStore, _runtimeInfo, TimeProvider.System)
            .CollectAsync(CancellationToken.None)).ShouldBeNull();
    }

    /* ========================================
     * YARDIMCILAR
     * ======================================== */

    private string RequestPath => Path.Combine(_paths.RolloutDirectory, UpdateAgentFiles.RequestFileName);

    private string PackagesDirectory => Path.Combine(_paths.RolloutDirectory, UpdateAgentFiles.PackagesDirectoryName);

    private Task<BranchBoxRolloutRunStatus> RunAsync() =>
        new BranchBoxRolloutService(
                new FixedIdentityStore(_identity),
                _client,
                _stateStore,
                _paths,
                _runtimeInfo,
                TimeProvider.System,
                NullLogger<BranchBoxRolloutService>.Instance)
            .RunOnceAsync();

    private async Task<byte[]> TargetAsync(
        long sequence,
        string version,
        RSA? signer = null,
        string? packageSha256 = null,
        string keyId = KeyId)
    {
        var package = await BuildPackageAsync(version, signer ?? _signingKey, keyId);
        _client.Package = package;
        _client.Response = Response(sequence, enabled: true);
        _client.Response.HasTarget = true;
        _client.Response.ReleaseId = Guid.NewGuid();
        _client.Response.TargetVersion = version;
        _client.Response.PackageSha256 = packageSha256 ?? Convert.ToHexString(SHA256.HashData(package)).ToLowerInvariant();
        _client.Response.PackageSizeBytes = package.Length;
        _client.Response.SigningKeyId = keyId;
        return package;
    }

    private static BranchBoxDesiredStateResponseDto Response(long sequence, bool enabled) => new()
    {
        Accepted = true,
        IsEnabled = enabled,
        ProtocolVersion = BranchBoxRolloutConsts.DesiredStateProtocolVersion,
        ServerTime = DateTime.UtcNow,
        ExpiresAt = DateTime.UtcNow.AddHours(24),
        Sequence = sequence,
        MaintenanceWindowStart = "03:00",
        MaintenanceWindowEnd = "05:00",
        TimeZone = "Europe/Istanbul"
    };

    private static async Task<byte[]> BuildPackageAsync(string version, RSA signer, string keyId)
    {
        var payload = System.Text.Encoding.UTF8.GetBytes("branchbox " + version);
        var payloadDirectory = Path.Combine(Path.GetTempPath(), "rest331-payload-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(payloadDirectory);

        try
        {
            await File.WriteAllBytesAsync(Path.Combine(payloadDirectory, "Restaurant.BranchBox.dll"), payload);
            var manifest = new BranchBoxPackageManifest
            {
                PackageId = "restaurant-branchbox",
                Version = version,
                RuntimeIdentifier = "win-x64",
                TargetSchemaVersion = "20260918000000_REST331",
                PayloadSha256 = await PackagePayloadHasher.ComputeDirectoryAsync(payloadDirectory),
                PublishedAtUtc = DateTimeOffset.UtcNow,
                SigningKeyId = keyId
            };
            var manifestBytes = JsonSerializer.SerializeToUtf8Bytes(manifest, new JsonSerializerOptions(JsonSerializerDefaults.Web));

            using var output = new MemoryStream();
            using (var archive = new ZipArchive(output, ZipArchiveMode.Create, leaveOpen: true))
            {
                await WriteAsync(archive, "manifest.json", manifestBytes);
                await WriteAsync(archive, "manifest.sig",
                    signer.SignData(manifestBytes, HashAlgorithmName.SHA256, RSASignaturePadding.Pss));
                await WriteAsync(archive, "payload/Restaurant.BranchBox.dll", payload);
            }

            return output.ToArray();
        }
        finally
        {
            Directory.Delete(payloadDirectory, recursive: true);
        }
    }

    private static async Task WriteAsync(ZipArchive archive, string name, byte[] content)
    {
        await using var stream = archive.CreateEntry(name).Open();
        await stream.WriteAsync(content);
    }

    public void Dispose()
    {
        _signingKey.Dispose();
        try
        {
            Directory.Delete(_root, recursive: true);
        }
        catch (IOException)
        {
        }
    }

    private sealed class FixedIdentityStore(BranchBoxIdentity identity) : IBranchBoxIdentityStore
    {
        public Task<BranchBoxIdentity?> ReadAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult<BranchBoxIdentity?>(identity);

        public Task SaveAsync(BranchBoxIdentity value, CancellationToken cancellationToken = default) => Task.CompletedTask;

        public Task MarkRevokedAsync(DateTime revokedAt, CancellationToken cancellationToken = default) => Task.CompletedTask;
    }

    private sealed class FakeRolloutClient : IBranchBoxRolloutClient
    {
        public BranchBoxDesiredStateResponseDto Response { get; set; } = Response(0, enabled: false);

        public byte[] Package { get; set; } = [];

        public bool SupportsRange { get; set; } = true;

        /// <summary>Doluysa indirme bu kadar bayt yazıldıktan sonra bağlantı kopmuş gibi kesilir.</summary>
        public int? FailAfterBytes { get; set; }

        public int DownloadCount { get; private set; }

        public List<long> Offsets { get; } = [];

        public List<BranchBoxSoftwareUpdateReportDto> Reports { get; } = [];

        public Task<BranchBoxDesiredStateResponseDto> GetDesiredStateAsync(
            BranchBoxDesiredStateRequestDto request, CancellationToken cancellationToken = default) =>
            Task.FromResult(Response);

        public Task<BranchBoxSoftwareUpdateReportResultDto> ReportAsync(
            BranchBoxSoftwareUpdateReportDto request, CancellationToken cancellationToken = default)
        {
            Reports.Add(request);
            return Task.FromResult(new BranchBoxSoftwareUpdateReportResultDto { Accepted = true, Recorded = true });
        }

        public async Task<bool> DownloadPackageAsync(
            Guid boxId, string credential, Guid releaseId, long offset, Stream destination,
            CancellationToken cancellationToken = default)
        {
            DownloadCount++;
            Offsets.Add(offset);

            var partial = SupportsRange && offset > 0;
            if (offset > 0 && !partial)
            {
                destination.SetLength(0);
                destination.Position = 0;
            }

            var start = partial ? (int)offset : 0;
            var end = FailAfterBytes is { } limit ? Math.Min(limit, Package.Length) : Package.Length;
            await destination.WriteAsync(Package.AsMemory(start, end - start), cancellationToken);

            if (FailAfterBytes != null)
            {
                throw new IOException("bağlantı koptu");
            }

            return partial;
        }
    }
}
