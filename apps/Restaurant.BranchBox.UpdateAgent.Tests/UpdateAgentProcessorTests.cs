using System.IO.Compression;
using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.Extensions.Logging.Abstractions;
using Restaurant.BranchBox.UpdateAgent;
using Restaurant.Devices.Packaging;
using Shouldly;
using Xunit;

namespace Restaurant.BranchBox.UpdateAgent.Tests;

/// <summary>
/// bkz. REST-331 Faz 3 - yetkili agent'ın kurulum isteğini işlemesi. Paket GERÇEK RSA-PSS imzasıyla
/// üretilir; updater süreci sahte koşucuyla temsil edilir (çıkış kodları sözleşmedir).
/// </summary>
public sealed class UpdateAgentProcessorTests : IDisposable
{
    private const string KeyId = "release-test";
    private static readonly DateTime InsideWindow = new(2026, 9, 18, 3, 30, 0, DateTimeKind.Utc);
    private static readonly DateTime OutsideWindow = new(2026, 9, 18, 14, 0, 0, DateTimeKind.Utc);

    private readonly string _root = Path.Combine(Path.GetTempPath(), "rest331-agent-" + Guid.NewGuid().ToString("N"));
    private readonly RSA _signingKey = RSA.Create(2048);
    private readonly FakeRunner _runner = new();
    private readonly UpdateAgentOptions _options;
    private DateTime _now = InsideWindow;

    public UpdateAgentProcessorTests()
    {
        _options = new UpdateAgentOptions(_root);
        Directory.CreateDirectory(_options.SigningKeysPath);
        Directory.CreateDirectory(_options.BoxPackagesDirectory);
        File.WriteAllText(Path.Combine(_options.SigningKeysPath, KeyId + ".pem"), _signingKey.ExportSubjectPublicKeyInfoPem());
        File.WriteAllText(_options.ActiveReleasePath, """{"version":"1.0.0","activatedAtUtc":"2026-09-01T00:00:00Z"}""");
    }

    [Fact]
    public async Task No_Request_Should_Be_Idle()
    {
        (await RunAsync()).ShouldBe(UpdateAgentRunResult.Idle);
        _runner.Calls.ShouldBeEmpty();
    }

    /// <summary>Paket agent'ın KENDİ dizinindeki kopyadan kurulur; kutunun dosyası updater'a hiç verilmez.</summary>
    [Fact]
    public async Task Valid_Request_In_Window_Should_Apply_Agent_Copy_And_Report_Healthy()
    {
        await RequestAsync(1, "2.0.0");

        (await RunAsync()).ShouldBe(UpdateAgentRunResult.Healthy);

        var applied = _runner.Calls.ShouldHaveSingleItem();
        Path.GetDirectoryName(applied).ShouldBe(_options.AgentPackagesDirectory);
        var status = await StatusAsync();
        status.Outcome.ShouldBe(UpdateAgentOutcome.Healthy);
        status.Sequence.ShouldBe(1);
        File.Exists(applied).ShouldBeFalse(); // sonuçlanan kurulumun kopyası silinir
    }

    /// <summary>Kabul kriteri 9: aynı teslimat ikinci kurulum oluşturmaz.</summary>
    [Fact]
    public async Task Same_Sequence_Should_Not_Be_Applied_Twice()
    {
        await RequestAsync(1, "2.0.0");
        await RunAsync();

        (await RunAsync()).ShouldBe(UpdateAgentRunResult.AlreadyHandled);
        _runner.Calls.Count.ShouldBe(1);
    }

    /// <summary>Sonuçlanmış istek için sonuç dosyası her turda yeniden yazılmaz; silinmişse geri yazılır.</summary>
    [Fact]
    public async Task Handled_Request_Should_Not_Rewrite_Status_Unless_Missing()
    {
        await RequestAsync(1, "2.0.0");
        await RunAsync();
        var written = File.GetLastWriteTimeUtc(_options.StatusPath);

        await Task.Delay(50);
        await RunAsync();
        File.GetLastWriteTimeUtc(_options.StatusPath).ShouldBe(written);

        File.Delete(_options.StatusPath);
        await RunAsync();
        (await StatusAsync()).Outcome.ShouldBe(UpdateAgentOutcome.Healthy);
    }

    /// <summary>Kabul kriteri 3: pencere dışında kurulum başlamaz.</summary>
    [Fact]
    public async Task Outside_Window_Should_Wait()
    {
        _now = OutsideWindow;
        await RequestAsync(1, "2.0.0");

        (await RunAsync()).ShouldBe(UpdateAgentRunResult.OutsideWindow);
        _runner.Calls.ShouldBeEmpty();
        File.Exists(_options.StatusPath).ShouldBeFalse();
    }

    /// <summary>Kabul kriteri 3'ün istisnası: güvenlik açısından zorunlu sürüm ve geçmiş son tarih.</summary>
    [Theory]
    [InlineData(true, false)]
    [InlineData(false, true)]
    public async Task Security_Or_Past_Deadline_Should_Bypass_Window(bool securityRequired, bool deadlinePassed)
    {
        _now = OutsideWindow;
        await RequestAsync(1, "2.0.0", securityRequired: securityRequired,
            deadline: deadlinePassed ? OutsideWindow.AddHours(-1) : null);

        (await RunAsync()).ShouldBe(UpdateAgentRunResult.Healthy);
    }

    /// <summary>Tazelenmeyen (çevrimdışı kutu) istek kurulmaz: o arada geri çekilmiş olabilir.</summary>
    [Fact]
    public async Task Expired_Request_Should_Not_Start()
    {
        await RequestAsync(1, "2.0.0", expiresAt: InsideWindow.AddMinutes(-1));

        (await RunAsync()).ShouldBe(UpdateAgentRunResult.Expired);
        _runner.Calls.ShouldBeEmpty();
    }

    [Fact]
    public async Task Hash_Mismatch_Should_Reject_Without_Starting_Updater()
    {
        await RequestAsync(1, "2.0.0", packageSha256: new string('0', 64));

        (await RunAsync()).ShouldBe(UpdateAgentRunResult.Rejected);

        _runner.Calls.ShouldBeEmpty();
        (await StatusAsync()).ErrorCode.ShouldBe(UpdateAgentErrorCodes.PackageHashMismatch);
    }

    /// <summary>Kutunun bildirdiği özet doğru olsa bile imza agent'ın anahtarıyla tutmalı.</summary>
    [Fact]
    public async Task Forged_Signature_Should_Reject()
    {
        using var forger = RSA.Create(2048);
        await RequestAsync(1, "2.0.0", signer: forger);

        (await RunAsync()).ShouldBe(UpdateAgentRunResult.Rejected);
        (await StatusAsync()).ErrorCode.ShouldBe(UpdateAgentErrorCodes.SignatureInvalid);
    }

    [Fact]
    public async Task Unknown_Signing_Key_Should_Reject()
    {
        await RequestAsync(1, "2.0.0", keyId: "rotated");

        await RunAsync();
        (await StatusAsync()).ErrorCode.ShouldBe(UpdateAgentErrorCodes.SigningKeyMissing);
    }

    /// <summary>Eski sürüme düşüş aktif release'e göre reddedilir (kutunun ne dediğinden bağımsız).</summary>
    [Fact]
    public async Task Downgrade_Against_Active_Release_Should_Reject()
    {
        File.WriteAllText(_options.ActiveReleasePath, """{"version":"3.0.0"}""");
        await RequestAsync(1, "2.0.0");

        (await RunAsync()).ShouldBe(UpdateAgentRunResult.Rejected);
        (await StatusAsync()).ErrorCode.ShouldBe(UpdateAgentErrorCodes.Incompatible);
    }

    [Fact]
    public async Task Version_Different_From_Request_Should_Reject()
    {
        await RequestAsync(1, "2.0.0", requestedVersion: "2.5.0");

        await RunAsync();
        (await StatusAsync()).ErrorCode.ShouldBe(UpdateAgentErrorCodes.VersionMismatch);
    }

    /// <summary>İstekteki paket adı yol içeremez: agent kutunun gösterdiği bir yere gitmez.</summary>
    [Theory]
    [InlineData("../secret.zip")]
    [InlineData("..\\secret.zip")]
    [InlineData("C:\\temp\\x.zip")]
    [InlineData("sub/x.zip")]
    public async Task Path_In_Package_Name_Should_Reject(string fileName)
    {
        await RequestAsync(1, "2.0.0", fileNameOverride: fileName);

        (await RunAsync()).ShouldBe(UpdateAgentRunResult.Rejected);
        _runner.Calls.ShouldBeEmpty();
        (await StatusAsync()).ErrorCode.ShouldBe(UpdateAgentErrorCodes.InvalidRequest);
    }

    /// <summary>Açık kasa: arıza değil erteleme; sonraki turda yeniden denenir.</summary>
    [Fact]
    public async Task Deferred_Should_Retry_On_Next_Run()
    {
        await RequestAsync(1, "2.0.0");
        _runner.ExitCodes.Enqueue(UpdaterExitCodes.Deferred);

        (await RunAsync()).ShouldBe(UpdateAgentRunResult.Deferred);
        (await StatusAsync()).Outcome.ShouldBe(UpdateAgentOutcome.Deferred);

        (await RunAsync()).ShouldBe(UpdateAgentRunResult.Healthy);
        _runner.Calls.Count.ShouldBe(2);
    }

    /// <summary>Kabul kriteri 5: sağlık kontrolü hatasında geri dönüş ve sebep bildirilir.</summary>
    [Theory]
    [InlineData(UpdaterExitCodes.RolledBack, UpdateAgentOutcome.RolledBack, UpdateAgentErrorCodes.UpdaterRolledBack)]
    [InlineData(UpdaterExitCodes.Failed, UpdateAgentOutcome.Failed, UpdateAgentErrorCodes.UpdaterFailed)]
    public async Task Failed_Update_Should_Report_Outcome_And_Not_Retry(
        int exitCode, UpdateAgentOutcome outcome, string errorCode)
    {
        await RequestAsync(1, "2.0.0");
        _runner.ExitCodes.Enqueue(exitCode);

        await RunAsync();
        var status = await StatusAsync();
        status.Outcome.ShouldBe(outcome);
        status.ErrorCode.ShouldBe(errorCode);

        (await RunAsync()).ShouldBe(UpdateAgentRunResult.AlreadyHandled);
        _runner.Calls.Count.ShouldBe(1);
    }

    /// <summary>
    /// Güvenli dönüş yapılamayan hatada kurulan kopya SAKLANIR: elle kurtarma aynı paketle aynı
    /// apply komutunu yeniden çalıştırmaktır; geri alınan kurulumun kopyası ise silinir.
    /// </summary>
    [Theory]
    [InlineData(UpdaterExitCodes.Failed, true)]
    [InlineData(UpdaterExitCodes.RolledBack, false)]
    public async Task Agent_Copy_Should_Be_Kept_Only_For_Manual_Recovery(int exitCode, bool kept)
    {
        await RequestAsync(1, "2.0.0");
        _runner.ExitCodes.Enqueue(exitCode);

        await RunAsync();

        File.Exists(_runner.Calls.Single()).ShouldBe(kept);
    }

    [Fact]
    public async Task Updater_Timeout_Should_Be_Failed()
    {
        await RequestAsync(1, "2.0.0");
        _runner.ExitCodes.Enqueue(null);

        (await RunAsync()).ShouldBe(UpdateAgentRunResult.Failed);
        (await StatusAsync()).ErrorCode.ShouldBe(UpdateAgentErrorCodes.UpdaterTimeout);
    }

    /// <summary>
    /// Kurulum sürerken agent/makine yeniden başladı: istek ya da pencere olmasa bile sürdürülür —
    /// bakım işareti yüzünden şube o an zaten satış yapamıyor.
    /// </summary>
    [Fact]
    public async Task Interrupted_Apply_Should_Resume_Without_Request_Or_Window()
    {
        await RequestAsync(1, "2.0.0");
        _runner.ThrowOnce = true;
        await Should.ThrowAsync<IOException>(() => RunAsync());

        File.Delete(_options.RequestPath);
        _now = OutsideWindow;

        (await RunAsync()).ShouldBe(UpdateAgentRunResult.Healthy);
        _runner.Calls.Count.ShouldBe(2);
    }

    /* ========================================
     * YARDIMCILAR
     * ======================================== */

    private Task<UpdateAgentRunResult> RunAsync() =>
        new UpdateAgentProcessor(_options, _runner, new FixedTimeProvider(() => _now),
            NullLogger<UpdateAgentProcessor>.Instance).RunOnceAsync();

    private async Task<UpdateAgentStatus> StatusAsync() =>
        (await UpdateAgentFiles.ReadAsync<UpdateAgentStatus>(_options.StatusPath)).ShouldNotBeNull();

    private async Task RequestAsync(
        long sequence,
        string version,
        RSA? signer = null,
        string keyId = KeyId,
        string? packageSha256 = null,
        bool securityRequired = false,
        DateTime? deadline = null,
        DateTime? expiresAt = null,
        string? requestedVersion = null,
        string? fileNameOverride = null)
    {
        var package = await BuildPackageAsync(version, signer ?? _signingKey, keyId);
        var fileName = $"branchbox-{version}.zip";
        await File.WriteAllBytesAsync(Path.Combine(_options.BoxPackagesDirectory, fileName), package);

        await UpdateAgentFiles.WriteAtomicAsync(_options.RequestPath, new UpdateAgentRequest
        {
            Sequence = sequence,
            TargetVersion = requestedVersion ?? version,
            PackageFileName = fileNameOverride ?? fileName,
            PackageSha256 = packageSha256 ?? Convert.ToHexString(SHA256.HashData(package)).ToLowerInvariant(),
            IsSecurityRequired = securityRequired,
            ApplyDeadline = deadline,
            MaintenanceWindowStart = "03:00",
            MaintenanceWindowEnd = "05:00",
            TimeZone = "UTC",
            ExpiresAt = expiresAt ?? InsideWindow.AddHours(24),
            CreatedAt = InsideWindow
        });
    }

    private static async Task<byte[]> BuildPackageAsync(string version, RSA signer, string keyId)
    {
        var payload = System.Text.Encoding.UTF8.GetBytes("branchbox " + version);
        var directory = Path.Combine(Path.GetTempPath(), "rest331-agent-payload-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);

        try
        {
            await File.WriteAllBytesAsync(Path.Combine(directory, "Restaurant.BranchBox.dll"), payload);
            var manifest = new BranchBoxPackageManifest
            {
                PackageId = "restaurant-branchbox",
                Version = version,
                RuntimeIdentifier = "win-x64",
                TargetSchemaVersion = "20260918000000_REST331",
                PayloadSha256 = await PackagePayloadHasher.ComputeDirectoryAsync(directory),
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
            Directory.Delete(directory, recursive: true);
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

    private sealed class FixedTimeProvider(Func<DateTime> now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => new(now(), TimeSpan.Zero);
    }

    private sealed class FakeRunner : IUpdaterRunner
    {
        public List<string> Calls { get; } = [];

        public Queue<int?> ExitCodes { get; } = new();

        /// <summary>Bir kez süreç yarıda ölmüş gibi davran (agent turu istisnayla biter).</summary>
        public bool ThrowOnce { get; set; }

        public Task<int?> ApplyAsync(string packagePath, CancellationToken cancellationToken)
        {
            Calls.Add(packagePath);
            if (ThrowOnce)
            {
                ThrowOnce = false;
                throw new IOException("güç kesildi");
            }

            return Task.FromResult(ExitCodes.Count > 0 ? ExitCodes.Dequeue() : UpdaterExitCodes.Success);
        }
    }
}
