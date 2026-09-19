using Restaurant.Devices.Certificates;
using Restaurant.Devices.ChannelHealth;
using Restaurant.Devices.Dtos;
using Restaurant.Devices.Entities;
using Restaurant.Devices.Services;
using Restaurant.Shared.Organizations;
using Shouldly;
using System;
using System.Linq;
using System.Security.Cryptography;
using System.Threading.Tasks;
using Volo.Abp.Data;
using Volo.Abp.Domain.Repositories;
using Volo.Abp.MultiTenancy;
using Volo.Abp.SettingManagement;
using Volo.Abp.Timing;
using Xunit;

namespace Restaurant.Devices.Tests.ApplicationServices;

/// <summary>
/// bkz. REST-331 Faz 4 - kutunun LAN sertifikası ucu ve bulut verme turu. Otorite sahte ama
/// sertifika GERÇEK (sahte CA imzalı): anahtar eşleştirme ve zincir çözme gerçekten çalışır.
/// </summary>
public class BranchBoxCertificateAgent_Tests : DevicesIntegrationTestBase
{
    private const string LanAddress = "192.168.1.20";

    private readonly IBranchBoxCertificateAgentAppService _agent;
    private readonly IBranchBoxAppService _boxAppService;
    private readonly IHostBranchBoxAppService _hostBoxAppService;
    private readonly BranchBoxCertificateManager _manager;
    private readonly TestCertificateAuthority _authority;
    private readonly ISettingManager _settingManager;
    private readonly ICurrentTenant _currentTenant;

    public BranchBoxCertificateAgent_Tests()
    {
        _agent = GetRequiredService<IBranchBoxCertificateAgentAppService>();
        _boxAppService = GetRequiredService<IBranchBoxAppService>();
        _hostBoxAppService = GetRequiredService<IHostBranchBoxAppService>();
        _manager = GetRequiredService<BranchBoxCertificateManager>();
        _authority = GetRequiredService<TestCertificateAuthority>();
        _settingManager = GetRequiredService<ISettingManager>();
        _currentTenant = GetRequiredService<ICurrentTenant>();
    }

    /// <summary>Kanal varsayılan kapalı: ad dönmez, kutu anahtar üretmeye başlamaz.</summary>
    [Fact]
    public async Task Disabled_Tenant_Should_Get_No_HostName()
    {
        var box = await CreateBoxAsync();

        var response = await ExchangeAsync(box);

        response.Accepted.ShouldBeTrue();
        response.IsEnabled.ShouldBeFalse();
        response.HostName.ShouldBeNull();
    }

    [Fact]
    public async Task Wrong_Credential_Should_Not_Be_Accepted()
    {
        var box = await CreateBoxAsync();
        await EnableAsync(box.TenantId);

        var response = await ExchangeAsync(box with { Credential = "yanlış" });

        response.Accepted.ShouldBeFalse();
        response.HostName.ShouldBeNull();
    }

    /// <summary>
    /// Uçtan uca: ad öğrenilir → CSR gönderilir → tur sertifikayı verir ve A kaydını yazar →
    /// kutu zinciri alır; kanalın hedefi verilen sertifikanın parmak izidir.
    /// </summary>
    [Fact]
    public async Task Csr_Should_Be_Issued_Delivered_And_Published()
    {
        var box = await CreateBoxAsync();
        await EnableAsync(box.TenantId);

        var first = await ExchangeAsync(box);
        first.IsEnabled.ShouldBeTrue();
        first.HostName.ShouldBe(BranchBoxHostNames.For(box.Id, DevicesTestsModule.CertificateZone));
        first.HostName!.ShouldStartWith("b-");
        first.RequestStatus.ShouldBeNull();

        using var key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        var submitted = await ExchangeAsync(box, TestCertificateAuthority.CreateCsr(key, first.HostName), LanAddress);
        submitted.RequestStatus.ShouldBe(BranchBoxCertificateRequestStatus.Pending);
        submitted.CertificateChainPem.ShouldBeNull();

        (await _manager.ProcessDueAsync()).ShouldBe(1);

        var delivered = await ExchangeAsync(box);
        delivered.RequestStatus.ShouldBe(BranchBoxCertificateRequestStatus.Issued);
        delivered.CertificateChainPem.ShouldNotBeNull();
        delivered.NotAfter.ShouldNotBeNull();

        var (leaf, intermediates) = BranchBoxCertificateInspector.ParseChain(delivered.CertificateChainPem);
        using (leaf)
        {
            intermediates.Count.ShouldBe(1);
            leaf.Thumbprint.ShouldBe(delivered.Thumbprint);
            leaf.MatchesHostname(first.HostName).ShouldBeTrue();
            BranchBoxCertificateInspector.PublicKeySha256(leaf)
                .ShouldBe(delivered.RequestPublicKeySha256);
        }

        _authority.PublishedRecords[first.HostName].ToString().ShouldBe(LanAddress);
        (await ReadChannelHealthAsync(box.Id)).ServedTargetVersion.ShouldBe(delivered.Thumbprint);

        // İş kalmadı: tur boş döner, otoriteye yeniden gidilmez.
        (await _manager.ProcessDueAsync()).ShouldBe(0);
        _authority.IssueCount.ShouldBe(1);
    }

    /// <summary>
    /// Aynı anahtarın tekrarı (kutu cevabı alamayıp yeniden gönderdi) talebi SIFIRLAMAZ; yoksa
    /// her tekrar otoritede yeni bir sipariş, yani hız sınırı yerdi.
    /// </summary>
    [Fact]
    public async Task Resubmitting_Same_Key_Should_Not_Reset_Request()
    {
        var box = await CreateBoxAsync();
        await EnableAsync(box.TenantId);
        var hostName = (await ExchangeAsync(box)).HostName!;

        using var key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        var csr = TestCertificateAuthority.CreateCsr(key, hostName);
        await ExchangeAsync(box, csr);
        await _manager.ProcessDueAsync();

        var again = await ExchangeAsync(box, csr);

        again.RequestStatus.ShouldBe(BranchBoxCertificateRequestStatus.Issued);
        again.CertificateChainPem.ShouldNotBeNull();
        (await _manager.ProcessDueAsync()).ShouldBe(0);
        _authority.IssueCount.ShouldBe(1);
    }

    /// <summary>Başka bir kutunun adına sertifika istenemez; talep açılmaz.</summary>
    [Fact]
    public async Task Csr_For_Another_Name_Should_Be_Rejected()
    {
        var box = await CreateBoxAsync();
        await EnableAsync(box.TenantId);
        var hostName = (await ExchangeAsync(box)).HostName!;

        using var key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        var otherName = BranchBoxHostNames.For(Guid.NewGuid(), DevicesTestsModule.CertificateZone);

        var foreign = await ExchangeAsync(box, TestCertificateAuthority.CreateCsr(key, otherName));
        foreign.ErrorCode.ShouldBe(BranchBoxCertificateErrorCodes.CsrHostNameMismatch);
        foreign.RequestStatus.ShouldBeNull();

        var extra = await ExchangeAsync(box, TestCertificateAuthority.CreateCsr(key, hostName, otherName));
        extra.ErrorCode.ShouldBe(BranchBoxCertificateErrorCodes.CsrHostNameMismatch);

        (await _manager.ProcessDueAsync()).ShouldBe(0);
    }

    /// <summary>Kamuya açık adres A kaydına yazılmaz: kutu adı başkasının sunucusunu gösterirdi.</summary>
    [Fact]
    public async Task Public_Lan_Address_Should_Be_Rejected()
    {
        var box = await CreateBoxAsync();
        await EnableAsync(box.TenantId);

        var response = await ExchangeAsync(box, lanAddress: "8.8.8.8");

        response.ErrorCode.ShouldBe(BranchBoxCertificateErrorCodes.LanAddressNotPrivate);
        await _manager.ProcessDueAsync();
        _authority.PublishedRecords.ShouldBeEmpty();
    }

    /// <summary>Geçici hata geri çekilmeyle yeniden denenir; kalıcı hata talebi kapatır.</summary>
    [Fact]
    public async Task Transient_Failure_Should_Back_Off_And_Permanent_Failure_Should_Close_Request()
    {
        var box = await CreateBoxAsync();
        await EnableAsync(box.TenantId);
        var hostName = (await ExchangeAsync(box)).HostName!;

        using var key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        await ExchangeAsync(box, TestCertificateAuthority.CreateCsr(key, hostName));

        _authority.FailNext = new BranchBoxCertificateIssueException("Certificate:IssuanceFailed:rateLimited", false, "sınır");
        await _manager.ProcessDueAsync();

        var row = await ReadRowAsync(box.Id);
        row.RequestStatus.ShouldBe(BranchBoxCertificateRequestStatus.Pending);
        row.Attempts.ShouldBe(1);
        row.ErrorCode.ShouldBe("Certificate:IssuanceFailed:rateLimited");
        row.NextAttemptAt.ShouldNotBeNull();
        row.NextAttemptAt!.Value.ShouldBeGreaterThan(GetRequiredService<IClock>().Now.AddMinutes(4));

        // Geri çekilme süresince tur talebe dokunmaz.
        (await _manager.ProcessDueAsync()).ShouldBe(0);

        // Süre dolmuş gibi yapıp kalıcı hata ver.
        await WithUnitOfWorkAsync(async () =>
        {
            using (DisableScopeFilters())
            {
                var repository = GetRequiredService<IRepository<BranchBoxLanCertificate, Guid>>();
                var stored = await repository.SingleAsync(x => x.BranchBoxId == box.Id);
                stored.Defer(GetRequiredService<IClock>().Now.AddMinutes(-1));
                await repository.UpdateAsync(stored);
            }
        });

        _authority.FailNext = new BranchBoxCertificateIssueException("Certificate:IssuanceFailed:caa", true, "caa");
        await _manager.ProcessDueAsync();

        row = await ReadRowAsync(box.Id);
        row.RequestStatus.ShouldBe(BranchBoxCertificateRequestStatus.Failed);
        row.NextAttemptAt.ShouldBeNull();
        (await ExchangeAsync(box)).ErrorCode.ShouldBe("Certificate:IssuanceFailed:caa");
    }

    /// <summary>Anahtarı CSR'la tutmayan sertifika kutuda asla etkinleşemez; yazılmaz.</summary>
    [Fact]
    public async Task Certificate_For_Foreign_Key_Should_Not_Be_Stored()
    {
        var box = await CreateBoxAsync();
        await EnableAsync(box.TenantId);
        var hostName = (await ExchangeAsync(box)).HostName!;

        using var key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        await ExchangeAsync(box, TestCertificateAuthority.CreateCsr(key, hostName));

        _authority.IssueForForeignKey = true;
        await _manager.ProcessDueAsync();

        var response = await ExchangeAsync(box);
        response.RequestStatus.ShouldBe(BranchBoxCertificateRequestStatus.Pending);
        response.ErrorCode.ShouldBe(BranchBoxCertificateErrorCodes.KeyMismatch);
        response.CertificateChainPem.ShouldBeNull();
        (await ReadRowAsync(box.Id)).CertificateChainPem.ShouldBeNull();
    }

    /// <summary>
    /// Verme sürerken kutu YENİ anahtarla CSR gönderirse eski sonuç yazılmaz; yeni talep sırada kalır.
    /// Aksi hâlde kutuya elindeki anahtarla eşleşmeyen bir sertifika teslim edilirdi.
    /// </summary>
    [Fact]
    public async Task New_Csr_During_Issuance_Should_Discard_Stale_Result()
    {
        var box = await CreateBoxAsync();
        await EnableAsync(box.TenantId);
        var hostName = (await ExchangeAsync(box)).HostName!;

        using var oldKey = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        using var newKey = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        await ExchangeAsync(box, TestCertificateAuthority.CreateCsr(oldKey, hostName));

        _authority.OnIssue = async () =>
        {
            _authority.OnIssue = null;
            await ExchangeAsync(box, TestCertificateAuthority.CreateCsr(newKey, hostName));
        };
        await _manager.ProcessDueAsync();

        var row = await ReadRowAsync(box.Id);
        row.RequestStatus.ShouldBe(BranchBoxCertificateRequestStatus.Pending);
        row.CertificateChainPem.ShouldBeNull();

        await _manager.ProcessDueAsync();

        var delivered = await ExchangeAsync(box);
        var (leaf, _) = BranchBoxCertificateInspector.ParseChain(delivered.CertificateChainPem!);
        using (leaf)
        {
            var expected = System.Security.Cryptography.X509Certificates.PublicKey.CreateFromSubjectPublicKeyInfo(
                newKey.ExportSubjectPublicKeyInfo(), out _);
            BranchBoxCertificateInspector.PublicKeySha256(leaf)
                .ShouldBe(BranchBoxCertificateInspector.PublicKeySha256(expected));
        }
    }

    /// <summary>
    /// Bayrağı sonradan kapatılan kiracının talebi işlenmez ve bir saat ertelenir; yoksa işlenemeyen
    /// satırlar her turda sıranın başını tutup diğer kutuları aç bırakırdı.
    /// </summary>
    [Fact]
    public async Task Disabled_Tenant_Row_Should_Be_Deferred()
    {
        var box = await CreateBoxAsync();
        await EnableAsync(box.TenantId);
        var hostName = (await ExchangeAsync(box)).HostName!;

        using var key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        await ExchangeAsync(box, TestCertificateAuthority.CreateCsr(key, hostName), LanAddress);
        await _settingManager.SetForTenantAsync(box.TenantId, DevicesSettings.CertificatesEnabled, "false");

        (await _manager.ProcessDueAsync()).ShouldBe(1);

        _authority.IssueCount.ShouldBe(0);
        _authority.PublishedRecords.ShouldBeEmpty();
        var row = await ReadRowAsync(box.Id);
        row.NextAttemptAt!.Value.ShouldBeGreaterThan(GetRequiredService<IClock>().Now.AddMinutes(50));
        (await _manager.ProcessDueAsync()).ShouldBe(0);
    }

    [Fact]
    public void HostName_Should_Be_Opaque_Stable_And_Lowercase()
    {
        var id = Guid.Parse("7f3a9c2e-41d0-4b5a-9d11-1234567890ab");

        var name = BranchBoxHostNames.For(id, "Box.GustoERP.com.");

        name.ShouldBe(BranchBoxHostNames.For(id, "box.gustoerp.com"));
        name.ShouldMatch("^b-[0-9a-f]{12}\\.box\\.gustoerp\\.com$");
        name.ShouldNotContain(id.ToString("N")[..8]);
    }

    private async Task<TestBox> CreateBoxAsync()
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

            return new TestBox(box.Id, tenantId, enrolled.Credential);
        });
    }

    private Task EnableAsync(Guid tenantId) =>
        _settingManager.SetForTenantAsync(tenantId, DevicesSettings.CertificatesEnabled, "true");

    /* ----------------------------------------
     * Okuma uçları (bkz. REST-331 Faz 5/6)
     * ---------------------------------------- */

    /// <summary>
    /// Filo görünümü en acil durumu başa koyar; "yalnız sorunlar" süzgeci sağlıklı kutuyu gizler.
    /// Süre kutunun SUNDUĞU sertifikadan okunur.
    /// </summary>
    [Fact]
    public async Task Host_List_Should_Put_Urgent_First_And_Filter_Problems()
    {
        var healthy = await CreateBoxAsync();
        var expiring = await CreateBoxAsync();
        await EnableAsync(healthy.TenantId);
        await EnableAsync(expiring.TenantId);

        await IssueAndActivateAsync(healthy);
        await ExchangeAsync(expiring, currentThumbprint: "elle-kurulmus",
            currentNotAfter: GetRequiredService<IClock>().Now.AddDays(5));

        var host = GetRequiredService<IHostBranchBoxCertificateAppService>();
        var all = await WithUowAsync(() => host.GetListAsync(new GetHostBranchBoxCertificatesDto()));
        var problems = await WithUowAsync(() => host.GetListAsync(new GetHostBranchBoxCertificatesDto { OnlyProblems = true }));

        all.Items.Select(x => x.BranchBoxId).ShouldBe(new[] { expiring.Id, healthy.Id });
        all.Items[0].Health.ShouldBe(BranchBoxCertificateHealth.ExpiringSoon);
        all.Items[1].Health.ShouldBe(BranchBoxCertificateHealth.Healthy);
        all.Items[1].ReportedThumbprint.ShouldBe(all.Items[1].Thumbprint);
        problems.Items.Select(x => x.BranchBoxId).ShouldBe(new[] { expiring.Id });
    }

    /// <summary>
    /// Kiracı kendi kutusunun adını görür (terminal kurulumu) ama başka kiracının kutusunu göremez;
    /// özet CSR ya da zincir taşımaz.
    /// </summary>
    [Fact]
    public async Task Tenant_Should_See_Only_Own_Box_Certificate()
    {
        var mine = await CreateBoxAsync();
        var other = await CreateBoxAsync();
        await EnableAsync(mine.TenantId);
        await EnableAsync(other.TenantId);
        var hostName = await IssueAndActivateAsync(mine);
        await ExchangeAsync(other);

        var tenant = GetRequiredService<IBranchBoxCertificateAppService>();
        var own = await InTenantAsync(mine.TenantId, () => tenant.GetAsync(mine.Id));
        var foreign = await InTenantAsync(mine.TenantId, () => tenant.GetAsync(other.Id));

        own.ShouldNotBeNull();
        own.HostName.ShouldBe(hostName);
        own.LanAddress.ShouldBe(LanAddress);
        own.Health.ShouldBe(BranchBoxCertificateHealth.Healthy);
        foreign.ShouldBeNull();
        typeof(BranchBoxCertificateSummaryDto).GetProperties().Select(x => x.Name)
            .ShouldNotContain(x => x.Contains("Pem") || x.Contains("Csr"));
    }

    /// <summary>Talep → verme → kutunun yeni parmak izini bildirmesi; adı döner.</summary>
    private async Task<string> IssueAndActivateAsync(TestBox box)
    {
        var hostName = (await ExchangeAsync(box)).HostName!;
        using var key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        await ExchangeAsync(box, TestCertificateAuthority.CreateCsr(key, hostName), LanAddress);
        await _manager.ProcessDueAsync();
        var issued = await ExchangeAsync(box);
        await ExchangeAsync(box, currentThumbprint: issued.Thumbprint, currentNotAfter: issued.NotAfter);
        return hostName;
    }

    private Task<BranchBoxCertificateExchangeResponseDto> ExchangeAsync(
        TestBox box,
        string? csrPem = null,
        string? lanAddress = null,
        string? currentThumbprint = null,
        DateTime? currentNotAfter = null) =>
        InTenantAsync(box.TenantId, () => _agent.ExchangeAsync(new BranchBoxCertificateExchangeRequestDto
        {
            BoxId = box.Id,
            Credential = box.Credential,
            ProtocolVersion = BranchBoxCertificateConsts.ProtocolVersion,
            CsrPem = csrPem,
            LanAddress = lanAddress,
            CurrentThumbprint = currentThumbprint,
            CurrentNotAfter = currentNotAfter
        }));

    private Task<BranchBoxLanCertificate> ReadRowAsync(Guid boxId) =>
        WithUowAsync(async () =>
        {
            using (DisableScopeFilters())
            {
                return await GetRequiredService<IRepository<BranchBoxLanCertificate, Guid>>()
                    .SingleAsync(x => x.BranchBoxId == boxId);
            }
        });

    private Task<BranchBoxChannelHealth> ReadChannelHealthAsync(Guid boxId) =>
        WithUowAsync(async () =>
        {
            using (DisableScopeFilters())
            {
                return await GetRequiredService<IRepository<BranchBoxChannelHealth, Guid>>()
                    .SingleAsync(x => x.BranchBoxId == boxId && x.Channel == BranchBoxChannel.CertificateRotation);
            }
        });

    private IDisposable DisableScopeFilters()
    {
        var dataFilter = GetRequiredService<IDataFilter>();
        var tenant = dataFilter.Disable<IMultiTenant>();
        var unit = dataFilter.Disable<IMultiOrganizationUnit>();
        return new CompositeDisposable(unit, tenant);
    }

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

    private sealed record TestBox(Guid Id, Guid TenantId, string Credential);

    private sealed class CompositeDisposable(params IDisposable[] items) : IDisposable
    {
        public void Dispose()
        {
            foreach (var item in items)
            {
                item.Dispose();
            }
        }
    }
}
