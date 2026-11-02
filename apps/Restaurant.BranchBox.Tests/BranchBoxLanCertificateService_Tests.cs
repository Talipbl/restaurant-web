using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Restaurant.BranchBox.Cloud;
using Restaurant.BranchBox.Security;
using Restaurant.BranchBox.Security.Certificates;
using Restaurant.Devices.Certificates;
using Restaurant.Devices.ChannelHealth;
using Restaurant.Devices.Dtos;
using Restaurant.Devices.Identity;
using Shouldly;
using Xunit;

namespace Restaurant.BranchBox.Tests;

/// <summary>
/// Kutunun LAN sertifikası turu: anahtar + CSR üretimi, bekleme, doğrulama,
/// TLS sınaması ve dizin değişimiyle etkinleştirme. Sertifika GERÇEK (sahte CA imzalı) ve mutlu yolda
/// el sıkışma sınaması gerçek bir loopback TLS bağlantısıdır.
/// </summary>
public sealed class BranchBoxLanCertificateService_Tests : IDisposable
{
    private const string HostName = "b-0123456789ab.box.test.local";

    private readonly string _root = Path.Combine(Path.GetTempPath(), "rest331-lancert-" + Guid.NewGuid().ToString("N"));
    private readonly TestAuthority _authority = new();
    private readonly FakeCertificateCloud _cloud;
    private readonly MutableTimeProvider _time = new(new DateTimeOffset(2026, 9, 18, 12, 0, 0, TimeSpan.Zero));
    private readonly BranchBoxLanCertificateStore _store;
    private readonly BranchBoxCertificateProvider _provider;
    private readonly BranchBoxLanCertificateOptions _options = new();
    private BranchBoxLanCertificateHandshakeProbe _probe = new();

    private readonly BranchBoxIdentity _identity = new()
    {
        BoxId = Guid.NewGuid(),
        TenantId = Guid.NewGuid(),
        OrganizationUnitId = Guid.NewGuid(),
        Credential = "kutu-sirri",
        ProvisionedAt = DateTime.UtcNow
    };

    public BranchBoxLanCertificateService_Tests()
    {
        _cloud = new FakeCertificateCloud(_authority);
        _store = new BranchBoxLanCertificateStore(Path.Combine(_root, "lan-cert"), NullLogger<BranchBoxLanCertificateStore>.Instance);
        _provider = new BranchBoxCertificateProvider(
            new BranchBoxOptions { TenantId = Guid.NewGuid(), OrganizationUnitId = Guid.NewGuid() },
            NullLogger<BranchBoxCertificateProvider>.Instance,
            _store);
    }

    [Fact]
    public async Task Disabled_Channel_Should_Stay_Idle_Without_Key()
    {
        _cloud.Enabled = false;

        (await RunAsync()).ShouldBe(BranchBoxLanCertificateRunStatus.Idle);

        _store.ReadPendingKey().ShouldBeNull();
        _cloud.Csrs.ShouldBeEmpty();
    }

    /// <summary>
    /// Uçtan uca: CSR gönderilir → bulut verir → kutu doğrular, TLS'te sınar, etkinleştirir;
    /// sağlayıcı yeni sertifikayı sunar ve bulut yeni parmak izini hemen öğrenir.
    /// </summary>
    [Fact]
    public async Task Issued_Certificate_Should_Be_Validated_Probed_And_Activated()
    {
        (await RunAsync()).ShouldBe(BranchBoxLanCertificateRunStatus.Pending);
        _cloud.Csrs.Count.ShouldBe(1);
        _cloud.LastLanAddress.ShouldBe("192.168.1.20");

        _cloud.Issue();
        (await RunAsync()).ShouldBe(BranchBoxLanCertificateRunStatus.Idle);

        var served = _provider.SelectCertificate();
        served.ShouldNotBeNull();
        served.MatchesHostname(HostName).ShouldBeTrue();
        served.HasPrivateKey.ShouldBeTrue();
        served.Thumbprint.ShouldBe(_cloud.IssuedThumbprint);

        var state = await _store.ReadStateAsync(CancellationToken.None);
        state.ActiveThumbprint.ShouldBe(_cloud.IssuedThumbprint);
        state.PendingPublicKeySha256.ShouldBeNull();
        state.ErrorCode.ShouldBeNull();
        _store.ReadPendingKey().ShouldBeNull();

        // Etkinleştirme bildirimi aynı turda gitti.
        _cloud.LastReportedThumbprint.ShouldBe(_cloud.IssuedThumbprint);

        // Yapacak iş kalmadı: yeni CSR üretilmez.
        (await RunAsync()).ShouldBe(BranchBoxLanCertificateRunStatus.Idle);
        _cloud.Csrs.Count.ShouldBe(1);
    }

    /// <summary>Bulutta talep sürerken aynı anahtar yeniden gönderilmez, yeni anahtar da üretilmez.</summary>
    [Fact]
    public async Task Pending_Request_Should_Not_Be_Resubmitted()
    {
        await RunAsync();
        (await RunAsync()).ShouldBe(BranchBoxLanCertificateRunStatus.Pending);
        (await RunAsync()).ShouldBe(BranchBoxLanCertificateRunStatus.Pending);

        _cloud.Csrs.Count.ShouldBe(1);
    }

    /// <summary>Bulut talebi kaybettiyse (anahtar özeti tutmuyor) AYNI anahtar yeniden gönderilir.</summary>
    [Fact]
    public async Task Lost_Request_Should_Be_Resubmitted_With_Same_Key()
    {
        await RunAsync();
        var firstKey = _cloud.CsrHash;
        _cloud.LoseRequest();

        (await RunAsync()).ShouldBe(BranchBoxLanCertificateRunStatus.Pending);

        _cloud.Csrs.Count.ShouldBe(2);
        _cloud.CsrHash.ShouldBe(firstKey);
    }

    /// <summary>
    /// Kalıcı başarısız talep hemen yeni anahtarla yenilenmez (hız sınırı); bekleme dolunca yeni
    /// anahtar üretilir.
    /// </summary>
    [Fact]
    public async Task Failed_Request_Should_Wait_Then_Retry_With_New_Key()
    {
        await RunAsync();
        var firstKey = _cloud.CsrHash;
        _cloud.Fail("Certificate:IssuanceFailed:caa");

        (await RunAsync()).ShouldBe(BranchBoxLanCertificateRunStatus.Failed);
        _cloud.Csrs.Count.ShouldBe(1);
        (await _store.ReadStateAsync(CancellationToken.None)).ErrorCode.ShouldBe("Certificate:IssuanceFailed:caa");

        _time.Advance(_options.FailedRequestRetryDelay + TimeSpan.FromMinutes(1));
        (await RunAsync()).ShouldBe(BranchBoxLanCertificateRunStatus.Pending);

        _cloud.Csrs.Count.ShouldBe(2);
        _cloud.CsrHash.ShouldNotBe(firstKey);
    }

    /// <summary>Anahtarı tutmayan sertifika etkinleşmez; anahtar atılır, sonraki tur yeni talep açar.</summary>
    [Fact]
    public async Task Certificate_For_Foreign_Key_Should_Not_Be_Activated()
    {
        await RunAsync();
        _cloud.Issue(forForeignKey: true);

        (await RunAsync()).ShouldBe(BranchBoxLanCertificateRunStatus.Failed);

        _provider.SelectCertificate().ShouldBeNull();
        (await _store.ReadStateAsync(CancellationToken.None)).ErrorCode.ShouldBe(BranchBoxCertificateErrorCodes.KeyMismatch);
        _store.ReadPendingKey().ShouldBeNull();

        (await RunAsync()).ShouldBe(BranchBoxLanCertificateRunStatus.Pending);
        _cloud.Csrs.Count.ShouldBe(2);
    }

    /// <summary>Güvenilmeyen köke zincirlenen sertifika etkinleşmez (varsayılan doğrulayıcı: işletim sistemi deposu).</summary>
    [Fact]
    public async Task Untrusted_Chain_Should_Not_Be_Activated()
    {
        await RunAsync();
        _cloud.Issue();

        (await RunAsync(new BranchBoxLanCertificateChainValidator())).ShouldBe(BranchBoxLanCertificateRunStatus.Failed);

        _provider.SelectCertificate().ShouldBeNull();
        (await _store.ReadStateAsync(CancellationToken.None)).ErrorCode.ShouldBe(BranchBoxCertificateErrorCodes.ChainInvalid);
    }

    /// <summary>
    /// TLS'te sunulamayan çift etkinleşmez; kutu elindeki sertifikayı sunmaya devam eder. Bu,
    /// Schannel'in ephemeral anahtarı reddettiği tuzağın emniyetidir.
    /// </summary>
    [Fact]
    public async Task Failed_Handshake_Probe_Should_Keep_Current_Certificate()
    {
        await ActivateFirstAsync();
        var original = _provider.SelectCertificate()!.Thumbprint;

        _time.Advance(TimeSpan.FromDays(80)); // yenileme penceresine gir
        _cloud.ExpiresInDays = 170;
        await RunAsync();
        _cloud.Issue();

        _probe = new FailingProbe();
        (await RunAsync()).ShouldBe(BranchBoxLanCertificateRunStatus.Failed);

        _provider.SelectCertificate()!.Thumbprint.ShouldBe(original);
        (await _store.ReadStateAsync(CancellationToken.None)).ErrorCode.ShouldBe(BranchBoxCertificateErrorCodes.HandshakeFailed);
    }

    /// <summary>
    /// Bitişe <c>RenewBeforeDays</c> kalınca yeni anahtarla yenilenir; önceki çift <c>previous</c>'a
    /// geçer ve etkin çift bozulursa sağlayıcı ona döner.
    /// </summary>
    [Fact]
    public async Task Expiring_Certificate_Should_Be_Renewed_And_Previous_Kept_For_Fallback()
    {
        await ActivateFirstAsync();
        var first = _provider.SelectCertificate()!.Thumbprint;

        _time.Advance(TimeSpan.FromDays(30)); // 60 gün kaldı: henüz değil
        (await RunAsync()).ShouldBe(BranchBoxLanCertificateRunStatus.Idle);
        _cloud.Csrs.Count.ShouldBe(1);

        _time.Advance(TimeSpan.FromDays(31)); // 29 gün kaldı
        _cloud.ExpiresInDays = 150;
        (await RunAsync()).ShouldBe(BranchBoxLanCertificateRunStatus.Pending);
        _cloud.Issue();
        (await RunAsync()).ShouldBe(BranchBoxLanCertificateRunStatus.Idle);

        var second = _provider.SelectCertificate()!.Thumbprint;
        second.ShouldNotBe(first);
        _store.GetPair(_store.PreviousDirectory).ShouldNotBeNull();

        // Etkin çift bozulursa önceki çift sunulur (yeni sağlayıcı: süreç yeniden başlamış gibi).
        File.WriteAllText(Path.Combine(_store.CurrentDirectory, BranchBoxLanCertificateStore.CertificateFileName), "bozuk");
        using var restarted = new BranchBoxCertificateProvider(
            new BranchBoxOptions { TenantId = Guid.NewGuid(), OrganizationUnitId = Guid.NewGuid() },
            NullLogger<BranchBoxCertificateProvider>.Instance,
            _store);
        restarted.SelectCertificate()!.Thumbprint.ShouldBe(first);
    }

    /// <summary>Bulut adı değişirse (bölge yapılandırması) sertifika süresi dolmadan yenilenir.</summary>
    [Fact]
    public async Task Changed_HostName_Should_Trigger_Renewal()
    {
        await ActivateFirstAsync();

        _cloud.HostName = "b-ba9876543210.box.test.local";
        (await RunAsync()).ShouldBe(BranchBoxLanCertificateRunStatus.Pending);

        _cloud.Csrs.Count.ShouldBe(2);
    }

    [Fact]
    public void Interrupted_Activation_Should_Be_Recovered()
    {
        var staging = Path.Combine(_store.RootDirectory, "staging");
        Directory.CreateDirectory(staging);
        File.WriteAllText(Path.Combine(staging, BranchBoxLanCertificateStore.CertificateFileName), "x");
        File.WriteAllText(Path.Combine(staging, BranchBoxLanCertificateStore.KeyFileName), "y");

        _store.Recover();

        Directory.Exists(staging).ShouldBeFalse();
        _store.GetPair(_store.CurrentDirectory).ShouldNotBeNull();
    }

    [Fact]
    public async Task Channel_Contributor_Should_Report_Served_Thumbprint()
    {
        await ActivateFirstAsync();

        var report = await CollectAsync();

        report.ShouldNotBeNull();
        report.Channel.ShouldBe(BranchBoxChannel.CertificateRotation);
        report.CapabilityVersion.ShouldBe(1);
        report.AppliedVersion.ShouldBe(_cloud.IssuedThumbprint);
        report.PendingCount.ShouldBe(0);
        report.ErrorCode.ShouldBeNull();
    }

    /// <summary>
    /// Sunulan sertifikanın süresi kanala düşer. Öncelik: süresi dolmuş →
    /// döngünün kendi hatası (yenilemenin neden yürümediği) → uyarı eşiği.
    /// </summary>
    [Fact]
    public async Task Channel_Should_Report_Expiry_With_Priority()
    {
        await ActivateFirstAsync(); // 90 gün

        _time.Advance(TimeSpan.FromDays(80)); // 10 gün kaldı
        (await CollectAsync())!.ErrorCode.ShouldBe(BranchBoxCertificateErrorCodes.ExpiringSoon);

        var state = await _store.ReadStateAsync(CancellationToken.None);
        state.ErrorCode = BranchBoxCertificateErrorCodes.HandshakeFailed;
        await _store.SaveStateAsync(state, CancellationToken.None);
        (await CollectAsync())!.ErrorCode.ShouldBe(BranchBoxCertificateErrorCodes.HandshakeFailed);

        _time.Advance(TimeSpan.FromDays(11));
        (await CollectAsync())!.ErrorCode.ShouldBe(BranchBoxCertificateErrorCodes.Expired);
    }

    /// <summary>
    /// Özel anahtar kutudan çıkmaz: buluta giden hiçbir istekte, durum dosyasında ve heartbeat
    /// raporunda anahtar malzemesi yoktur. Anahtar yalnız <c>pending/</c> ve <c>current/</c>'te durur.
    /// </summary>
    [Fact]
    public async Task Private_Key_Should_Never_Leave_Key_Files()
    {
        await RunAsync();
        using var pending = _store.ReadPendingKey()!;
        var privateScalar = Convert.ToBase64String(pending.ExportParameters(true).D!);
        _cloud.Issue();
        await RunAsync();

        var outbound = System.Text.Json.JsonSerializer.Serialize(_cloud.Requests);
        var stateFile = File.ReadAllText(Path.Combine(_store.RootDirectory, "state.json"));
        var report = System.Text.Json.JsonSerializer.Serialize(await CollectAsync());

        foreach (var text in new[] { outbound, stateFile, report })
        {
            text.ShouldNotContain("PRIVATE KEY");
            text.ShouldNotContain(privateScalar);
        }

        _cloud.Requests.ShouldContain(x => x.CsrPem != null); // yalnız CSR gitti
        Directory.GetFiles(_store.RootDirectory, "*.pem", SearchOption.AllDirectories)
            .Where(x => File.ReadAllText(x).Contains("PRIVATE KEY"))
            .Select(x => Path.GetFileName(Path.GetDirectoryName(x)))
            .ShouldBe(new[] { "current" });
    }

    private Task<Restaurant.Devices.ChannelHealth.BranchBoxChannelReport?> CollectAsync() =>
        new CertificateRotationChannelContributor(
                _store, _provider, _time,
                Options.Create(new BranchBoxOptions { TenantId = Guid.NewGuid(), OrganizationUnitId = Guid.NewGuid() }))
            .CollectAsync(CancellationToken.None);

    private async Task ActivateFirstAsync()
    {
        await RunAsync();
        _cloud.Issue();
        (await RunAsync()).ShouldBe(BranchBoxLanCertificateRunStatus.Idle);
    }

    private Task<BranchBoxLanCertificateRunStatus> RunAsync(BranchBoxLanCertificateChainValidator? validator = null) =>
        new BranchBoxLanCertificateService(
            new FixedIdentityStore(_identity),
            _cloud,
            _store,
            _provider,
            new FixedAddress("192.168.1.20"),
            validator ?? new TrustingValidator(_authority.Root),
            _probe,
            Options.Create(_options),
            _time,
            NullLogger<BranchBoxLanCertificateService>.Instance).RunOnceAsync();

    public void Dispose()
    {
        _provider.Dispose();
        _authority.Dispose();
        try
        {
            if (Directory.Exists(_root))
            {
                Directory.Delete(_root, recursive: true);
            }
        }
        catch (IOException)
        {
        }
    }

    /// <summary>Bulutun sertifika ucunun davranışı: ad, CSR denetimi, tek aktif talep, verme.</summary>
    private sealed class FakeCertificateCloud(TestAuthority authority) : IBranchBoxLanCertificateClient
    {
        public bool Enabled { get; set; } = true;

        public string HostName { get; set; } = BranchBoxLanCertificateService_Tests.HostName;

        public int ExpiresInDays { get; set; } = 90;

        public List<string> Csrs { get; } = [];

        public string? CsrHash { get; private set; }

        private string? _csrPem;
        private BranchBoxCertificateRequestStatus? _status;
        private string? _chain;
        private string? _errorCode;

        public string? IssuedThumbprint { get; private set; }

        public string? LastReportedThumbprint { get; private set; }

        public string? LastLanAddress { get; private set; }

        public List<BranchBoxCertificateExchangeRequestDto> Requests { get; } = [];

        public Task<BranchBoxCertificateExchangeResponseDto> ExchangeAsync(
            BranchBoxCertificateExchangeRequestDto request, CancellationToken cancellationToken = default)
        {
            Requests.Add(request);
            LastReportedThumbprint = request.CurrentThumbprint;
            LastLanAddress = request.LanAddress;

            var response = new BranchBoxCertificateExchangeResponseDto
            {
                Accepted = true,
                ProtocolVersion = BranchBoxCertificateConsts.ProtocolVersion,
                IsEnabled = Enabled,
                ServerTime = DateTime.UtcNow
            };
            if (!Enabled)
            {
                return Task.FromResult(response);
            }

            if (request.CsrPem != null)
            {
                Csrs.Add(request.CsrPem);
                var inspection = BranchBoxCertificateInspector.InspectCsr(request.CsrPem, HostName);
                if (!inspection.IsValid)
                {
                    response.ErrorCode = inspection.ErrorCode;
                }
                else if (inspection.PublicKeySha256 != CsrHash)
                {
                    CsrHash = inspection.PublicKeySha256;
                    _csrPem = request.CsrPem;
                    _status = BranchBoxCertificateRequestStatus.Pending;
                    _chain = null;
                    _errorCode = null;
                }
            }

            response.HostName = HostName;
            response.RequestStatus = _status;
            response.RequestPublicKeySha256 = CsrHash;
            response.ErrorCode ??= _errorCode;
            if (_status == BranchBoxCertificateRequestStatus.Issued)
            {
                response.CertificateChainPem = _chain;
                response.Thumbprint = IssuedThumbprint;
            }

            return Task.FromResult(response);
        }

        public void Issue(bool forForeignKey = false)
        {
            var request = CertificateRequest.LoadSigningRequestPem(
                _csrPem!, HashAlgorithmName.SHA256, CertificateRequestLoadOptions.UnsafeLoadCertificateExtensions);

            using var foreignKey = ECDsa.Create(ECCurve.NamedCurves.nistP256);
            if (forForeignKey)
            {
                var foreign = new CertificateRequest(request.SubjectName, foreignKey, HashAlgorithmName.SHA256);
                foreach (var extension in request.CertificateExtensions)
                {
                    foreign.CertificateExtensions.Add(extension);
                }

                request = foreign;
            }

            (_chain, IssuedThumbprint) = authority.Issue(request, ExpiresInDays);
            _status = BranchBoxCertificateRequestStatus.Issued;
        }

        public void Fail(string errorCode)
        {
            _status = BranchBoxCertificateRequestStatus.Failed;
            _errorCode = errorCode;
        }

        public void LoseRequest()
        {
            CsrHash = null;
            _status = null;
        }
    }

    /// <summary>Test CA'sı. Yaprak, çağrı anındaki GERÇEK saatle geçerli başlar.</summary>
    private sealed class TestAuthority : IDisposable
    {
        private readonly ECDsa _key = ECDsa.Create(ECCurve.NamedCurves.nistP256);

        public TestAuthority()
        {
            var request = new CertificateRequest("CN=Test Box CA", _key, HashAlgorithmName.SHA256);
            request.CertificateExtensions.Add(new X509BasicConstraintsExtension(true, false, 0, true));
            Root = request.CreateSelfSigned(DateTimeOffset.UtcNow.AddYears(-1), DateTimeOffset.UtcNow.AddYears(2));
        }

        public X509Certificate2 Root { get; }

        public (string Chain, string Thumbprint) Issue(CertificateRequest request, int validDays)
        {
            // Testin sanal saati ileri sarılabilir; sertifika bu yüzden geniş bir aralıkla geçerli.
            var notBefore = new DateTimeOffset(2026, 9, 1, 0, 0, 0, TimeSpan.Zero);
            using var leaf = request.Create(
                Root.SubjectName,
                X509SignatureGenerator.CreateForECDsa(_key),
                notBefore,
                new DateTimeOffset(2026, 9, 18, 12, 0, 0, TimeSpan.Zero).AddDays(validDays),
                RandomNumberGenerator.GetBytes(12));
            return (leaf.ExportCertificatePem() + "\n" + Root.ExportCertificatePem() + "\n", leaf.Thumbprint);
        }

        public void Dispose()
        {
            Root.Dispose();
            _key.Dispose();
        }
    }

    private sealed class TrustingValidator(X509Certificate2 root) : BranchBoxLanCertificateChainValidator
    {
        protected override void ConfigureTrust(X509ChainPolicy policy)
        {
            policy.TrustMode = X509ChainTrustMode.CustomRootTrust;
            policy.CustomTrustStore.Add(root);
        }
    }

    private sealed class FailingProbe : BranchBoxLanCertificateHandshakeProbe
    {
        public override Task<bool> CanServeAsync(string certificatePath, string keyPath, CancellationToken cancellationToken) =>
            Task.FromResult(false);
    }

    private sealed class FixedAddress(string address) : IBranchBoxLanAddressResolver
    {
        public string? Resolve() => address;

        public IReadOnlyList<string> ResolveAll() => [address];
    }

    private sealed class FixedIdentityStore(BranchBoxIdentity identity) : IBranchBoxIdentityStore
    {
        public Task<BranchBoxIdentity?> ReadAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult<BranchBoxIdentity?>(identity);

        public Task SaveAsync(BranchBoxIdentity value, CancellationToken cancellationToken = default) => Task.CompletedTask;

        public Task MarkRevokedAsync(DateTime revokedAt, CancellationToken cancellationToken = default) => Task.CompletedTask;
    }

    private sealed class MutableTimeProvider(DateTimeOffset start) : TimeProvider
    {
        private DateTimeOffset _now = start;

        public override DateTimeOffset GetUtcNow() => _now;

        public void Advance(TimeSpan by) => _now += by;
    }
}
