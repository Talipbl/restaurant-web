using System;
using System.IO;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using Microsoft.Extensions.Logging.Abstractions;
using Restaurant.BranchBox.Security;
using Shouldly;
using Xunit;

namespace Restaurant.BranchBox.Tests;

/// <summary>
/// bkz. REST-307 - LAN sertifikasının diskten yüklenmesi ve durumunun raporlanması.
///
/// Testler GERÇEK PEM dosyaları üretir ve gerçek bir <see cref="X509Certificate2"/> yükler;
/// sağlayıcıyı taklit etmek, tam da doğrulanması gereken şeyi (dosyadan yükleme ve yenileme
/// algılama) taklit etmek olurdu. Bu projede daha önce `curl -k` yeşil verirken tarayıcının
/// reddettiği bir sertifika hatası yaşandı (FED-163); sertifika işlerinde taklit güvenilmez.
/// </summary>
public sealed class BranchBoxCertificate_Tests
{
    /* ========================================
     * YÜKLEME
     * ======================================== */

    [Fact]
    public void Should_Load_Certificate_From_Pem_Pair()
    {
        using var fixture = new CertificateFixture();
        fixture.WritePem("sube1.gustoerp.com", DateTimeOffset.UtcNow.AddDays(60));

        using var provider = fixture.CreateProvider();

        var certificate = provider.SelectCertificate();

        certificate.ShouldNotBeNull();
        certificate!.Subject.ShouldContain("sube1.gustoerp.com");

        // Windows'ta PEM'den yüklenen anahtar ephemeral kalırsa Schannel sertifikayı TLS sunucu
        // sertifikası olarak KABUL ETMEZ; el sıkışma sessizce "sertifika yok" gibi başarısız olur.
        certificate.HasPrivateKey.ShouldBeTrue();
    }

    /// <summary>
    /// Yapılandırma yoksa süreç patlamaz, yalnızca TLS veremez. Açılışta patlamak kilitlenme
    /// üretirdi: sertifikayı indirecek senkron ancak kutu çalışıyorken çalışır.
    /// </summary>
    [Fact]
    public void Missing_Configuration_Should_Not_Throw_And_Should_Report_NotConfigured()
    {
        using var fixture = new CertificateFixture();
        using var provider = fixture.CreateProvider(configurePaths: false);

        provider.SelectCertificate().ShouldBeNull();

        var status = provider.GetStatus(DateTime.UtcNow);
        status.State.ShouldBe(BranchBoxCertificateState.NotConfigured);
        status.CanServeTls.ShouldBeFalse();
    }

    /// <summary>Yol verilmiş ama dosya henüz inmemişse: kutu ayakta, durum "eksik".</summary>
    [Fact]
    public void Configured_But_Absent_File_Should_Report_Missing()
    {
        using var fixture = new CertificateFixture();
        using var provider = fixture.CreateProvider();

        provider.SelectCertificate().ShouldBeNull();
        provider.GetStatus(DateTime.UtcNow).State.ShouldBe(BranchBoxCertificateState.Missing);
    }

    /* ========================================
     * YENİLEME (asıl mesele)
     * ======================================== */

    /// <summary>
    /// Sertifika bulutta yenilenip dosya olarak indiğinde, kutu YENİDEN BAŞLATILMADAN yeni
    /// sertifikayı kullanmalı. Sabit sertifika yüklense, yenileme ancak servis yeniden
    /// başlayınca etkili olurdu — şube gece yarısı yeniden başlatılmaz.
    /// </summary>
    [Fact]
    public void Renewed_Certificate_On_Disk_Should_Be_Picked_Up_Without_Restart()
    {
        using var fixture = new CertificateFixture();
        fixture.WritePem("sube1.gustoerp.com", DateTimeOffset.UtcNow.AddDays(3));

        using var provider = fixture.CreateProvider();
        var before = provider.SelectCertificate()!.NotAfter;

        // Bulut yeniledi, senkron dosyayı değiştirdi.
        fixture.WritePem("sube1.gustoerp.com", DateTimeOffset.UtcNow.AddDays(90));

        var after = provider.SelectCertificate()!.NotAfter;

        after.ShouldBeGreaterThan(before);
    }

    /// <summary>
    /// Yarım inmiş/bozuk dosya, ÇALIŞAN sertifikayı düşürmemeli. Bir yenileme hatası uğruna
    /// şubenin TLS'ini kaybetmek, sorunu büyütmek olurdu.
    /// </summary>
    [Fact]
    public void Corrupt_Renewal_Should_Keep_Serving_The_Previous_Certificate()
    {
        using var fixture = new CertificateFixture();
        fixture.WritePem("sube1.gustoerp.com", DateTimeOffset.UtcNow.AddDays(60));

        using var provider = fixture.CreateProvider();
        provider.SelectCertificate().ShouldNotBeNull();

        File.WriteAllText(fixture.CertificatePath, "-----BEGIN CERTIFICATE-----\nyarim-inmis\n-----END CERTIFICATE-----");

        provider.SelectCertificate().ShouldNotBeNull();
    }

    /* ========================================
     * DURUM RAPORLAMA
     * ======================================== */

    [Fact]
    public void Valid_Certificate_Should_Report_Remaining_Days()
    {
        using var fixture = new CertificateFixture();
        fixture.WritePem("sube1.gustoerp.com", DateTimeOffset.UtcNow.AddDays(60));

        using var provider = fixture.CreateProvider();
        var status = provider.GetStatus(DateTime.UtcNow);

        status.State.ShouldBe(BranchBoxCertificateState.Valid);
        status.CanServeTls.ShouldBeTrue();
        status.DaysUntilExpiry!.Value.ShouldBeInRange(58, 60);
    }

    /// <summary>Yenileme gecikmiş: hâlâ çalışıyor ama müdahale gerekiyor.</summary>
    [Fact]
    public void Certificate_Near_Expiry_Should_Report_ExpiringSoon_But_Still_Serve()
    {
        using var fixture = new CertificateFixture();
        fixture.WritePem("sube1.gustoerp.com", DateTimeOffset.UtcNow.AddDays(5));

        using var provider = fixture.CreateProvider(expiryWarningDays: 14);
        var status = provider.GetStatus(DateTime.UtcNow);

        status.State.ShouldBe(BranchBoxCertificateState.ExpiringSoon);
        status.CanServeTls.ShouldBeTrue();
    }

    /// <summary>Süresi dolmuş sertifikayı tarayıcı reddeder; şube fiilen durur.</summary>
    [Fact]
    public void Expired_Certificate_Should_Report_Expired_And_Cannot_Serve()
    {
        using var fixture = new CertificateFixture();
        fixture.WritePem("sube1.gustoerp.com", DateTimeOffset.UtcNow.AddDays(-1));

        using var provider = fixture.CreateProvider();
        var status = provider.GetStatus(DateTime.UtcNow);

        status.State.ShouldBe(BranchBoxCertificateState.Expired);
        status.CanServeTls.ShouldBeFalse();
        status.DaysUntilExpiry!.Value.ShouldBeLessThan(0);
    }

    private sealed class CertificateFixture : IDisposable
    {
        public CertificateFixture()
        {
            RootPath = Path.Combine(Path.GetTempPath(), "branchbox-cert-test-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(RootPath);
        }

        public string RootPath { get; }

        public string CertificatePath => Path.Combine(RootPath, "fullchain.pem");

        public string KeyPath => Path.Combine(RootPath, "privkey.pem");

        /// <summary>Let's Encrypt'in verdiği biçimde bir PEM çifti üretir.</summary>
        public void WritePem(string subjectName, DateTimeOffset notAfter)
        {
            using var key = RSA.Create(2048);
            var request = new CertificateRequest(
                $"CN={subjectName}",
                key,
                HashAlgorithmName.SHA256,
                RSASignaturePadding.Pkcs1);

            var san = new SubjectAlternativeNameBuilder();
            san.AddDnsName(subjectName);
            request.CertificateExtensions.Add(san.Build());

            // notBefore, notAfter'dan HER ZAMAN önce olmalı — süresi dolmuş sertifika üretirken
            // sabit "-1 gün" ikisini çakıştırıyordu.
            using var certificate = request.CreateSelfSigned(notAfter.AddDays(-90), notAfter);

            File.WriteAllText(CertificatePath, certificate.ExportCertificatePem());
            File.WriteAllText(KeyPath, key.ExportRSAPrivateKeyPem());
        }

        public BranchBoxCertificateProvider CreateProvider(
            bool configurePaths = true,
            int expiryWarningDays = 14)
        {
            var options = new BranchBoxOptions
            {
                TenantId = Guid.NewGuid(),
                OrganizationUnitId = Guid.NewGuid(),
                CertificateExpiryWarningDays = expiryWarningDays
            };

            if (configurePaths)
            {
                options.CertificatePath = CertificatePath;
                options.CertificateKeyPath = KeyPath;
            }

            return new BranchBoxCertificateProvider(
                options,
                NullLogger<BranchBoxCertificateProvider>.Instance);
        }

        public void Dispose()
        {
            if (Directory.Exists(RootPath))
            {
                Directory.Delete(RootPath, recursive: true);
            }
        }
    }
}
