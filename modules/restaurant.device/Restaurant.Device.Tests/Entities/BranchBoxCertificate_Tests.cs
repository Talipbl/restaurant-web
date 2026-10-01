using Restaurant.Devices.Certificates;
using Restaurant.Devices.Entities;
using Shouldly;
using System;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using Xunit;

namespace Restaurant.Devices.Tests.Entities;

/// <summary>bkz. REST-331 Faz 4 - CSR incelemesi ve sertifika satırının durum geçişleri.</summary>
public class BranchBoxCertificate_Tests
{
    private const string HostName = "b-0123456789ab.box.test.local";

    [Fact]
    public void Valid_P256_Csr_For_Own_Name_Should_Pass_With_Key_Hash()
    {
        using var key = ECDsa.Create(ECCurve.NamedCurves.nistP256);

        var inspection = BranchBoxCertificateInspector.InspectCsr(TestCertificateAuthority.CreateCsr(key, HostName), HostName);

        inspection.IsValid.ShouldBeTrue();
        var publicKey = PublicKey.CreateFromSubjectPublicKeyInfo(key.ExportSubjectPublicKeyInfo(), out _);
        inspection.PublicKeySha256.ShouldBe(BranchBoxCertificateInspector.PublicKeySha256(publicKey));
    }

    [Fact]
    public void Csr_Name_Comparison_Should_Ignore_Case()
    {
        using var key = ECDsa.Create(ECCurve.NamedCurves.nistP256);

        BranchBoxCertificateInspector.InspectCsr(TestCertificateAuthority.CreateCsr(key, HostName.ToUpperInvariant()), HostName)
            .IsValid.ShouldBeTrue();
    }

    [Fact]
    public void Rsa_And_P384_Keys_Should_Be_Rejected()
    {
        using var rsa = RSA.Create(2048);
        var rsaRequest = new CertificateRequest("CN=" + HostName, rsa, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        rsaRequest.CertificateExtensions.Add(San(HostName));

        using var p384 = ECDsa.Create(ECCurve.NamedCurves.nistP384);

        BranchBoxCertificateInspector.InspectCsr(rsaRequest.CreateSigningRequestPem(), HostName)
            .ErrorCode.ShouldBe(BranchBoxCertificateErrorCodes.CsrKeyNotAllowed);
        BranchBoxCertificateInspector.InspectCsr(TestCertificateAuthority.CreateCsr(p384, HostName), HostName)
            .ErrorCode.ShouldBe(BranchBoxCertificateErrorCodes.CsrKeyNotAllowed);
    }

    [Fact]
    public void Ip_San_Or_Foreign_Subject_Should_Be_Rejected()
    {
        using var key = ECDsa.Create(ECCurve.NamedCurves.nistP256);

        var withIp = new CertificateRequest("CN=" + HostName, key, HashAlgorithmName.SHA256);
        var san = new SubjectAlternativeNameBuilder();
        san.AddDnsName(HostName);
        san.AddIpAddress(System.Net.IPAddress.Parse("192.168.1.20"));
        withIp.CertificateExtensions.Add(san.Build());

        var foreignSubject = new CertificateRequest("CN=baska.example.com", key, HashAlgorithmName.SHA256);
        foreignSubject.CertificateExtensions.Add(San(HostName));

        var noSan = new CertificateRequest("CN=" + HostName, key, HashAlgorithmName.SHA256);

        BranchBoxCertificateInspector.InspectCsr(withIp.CreateSigningRequestPem(), HostName)
            .ErrorCode.ShouldBe(BranchBoxCertificateErrorCodes.CsrHostNameMismatch);
        BranchBoxCertificateInspector.InspectCsr(foreignSubject.CreateSigningRequestPem(), HostName)
            .ErrorCode.ShouldBe(BranchBoxCertificateErrorCodes.CsrHostNameMismatch);
        BranchBoxCertificateInspector.InspectCsr(noSan.CreateSigningRequestPem(), HostName)
            .ErrorCode.ShouldBe(BranchBoxCertificateErrorCodes.CsrHostNameMismatch);
    }

    /// <summary>İmzası tutmayan CSR (anahtar sahipliği kanıtlanmamış) reddedilir.</summary>
    [Fact]
    public void Tampered_Or_Garbage_Csr_Should_Be_Invalid()
    {
        using var key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        var pem = TestCertificateAuthority.CreateCsr(key, HostName);
        var fields = PemEncoding.Find(pem);
        var der = Convert.FromBase64String(pem[fields.Base64Data]);
        der[^3] ^= 0xFF; // imzanın içinden bir bayt
        var tampered = PemEncoding.WriteString("CERTIFICATE REQUEST", der);

        BranchBoxCertificateInspector.InspectCsr(tampered, HostName)
            .ErrorCode.ShouldBe(BranchBoxCertificateErrorCodes.CsrInvalid);
        BranchBoxCertificateInspector.InspectCsr("çöp", HostName)
            .ErrorCode.ShouldBe(BranchBoxCertificateErrorCodes.CsrInvalid);
    }

    [Theory]
    [InlineData("10.0.0.5", true)]
    [InlineData("172.16.0.1", true)]
    [InlineData("172.31.255.254", true)]
    [InlineData("192.168.1.20", true)]
    [InlineData("172.32.0.1", false)]
    [InlineData("8.8.8.8", false)]
    [InlineData("127.0.0.1", false)]
    [InlineData("169.254.1.1", false)]
    [InlineData("fd00::1", false)]
    [InlineData("192.168.001.020", false)]
    [InlineData("", false)]
    [InlineData(null, false)]
    public void Lan_Address_Should_Be_Private_Ipv4(string? address, bool expected)
    {
        BranchBoxCertificateInspector.IsPrivateLanAddress(address).ShouldBe(expected);
    }

    [Fact]
    public void Failure_Backoff_Should_Grow_And_Close_After_Max_Attempts()
    {
        var row = CreateRow();
        var now = new DateTime(2026, 9, 18, 12, 0, 0, DateTimeKind.Utc);
        row.Submit("csr", "key-1", now);

        var delays = new System.Collections.Generic.List<TimeSpan>();
        for (var i = 0; i < BranchBoxCertificateConsts.MaxIssueAttempts; i++)
        {
            row.BeginIssue(row.NextAttemptAt!.Value, TimeSpan.FromMinutes(15));
            var failedAt = row.NextAttemptAt!.Value;
            row.FailIssue("Certificate:IssuanceFailed", permanent: false, failedAt);
            if (row.NextAttemptAt != null)
            {
                delays.Add(row.NextAttemptAt.Value - failedAt);
            }
        }

        delays.ShouldBe(new[] { TimeSpan.FromMinutes(5), TimeSpan.FromMinutes(15), TimeSpan.FromMinutes(45), TimeSpan.FromMinutes(135) });
        row.RequestStatus.ShouldBe(BranchBoxCertificateRequestStatus.Failed);

        // Kalıcı başarısız talep ancak YENİ anahtarla açılır.
        row.Submit("csr", "key-1", now).ShouldBeFalse();
        row.Submit("csr-2", "key-2", now).ShouldBeTrue();
        row.RequestStatus.ShouldBe(BranchBoxCertificateRequestStatus.Pending);
        row.Attempts.ShouldBe(0);
    }

    [Fact]
    public void Leased_Request_Should_Not_Be_Taken_Twice_Until_Lease_Expires()
    {
        var row = CreateRow();
        var now = DateTime.UtcNow;
        row.Submit("csr", "key-1", now);
        row.BeginIssue(now, TimeSpan.FromMinutes(15));

        row.IsIssueDue(now.AddMinutes(1)).ShouldBeFalse();
        Should.Throw<Volo.Abp.BusinessException>(() => row.BeginIssue(now.AddMinutes(1), TimeSpan.FromMinutes(15)));
        row.IsIssueDue(now.AddMinutes(16)).ShouldBeTrue();
    }

    [Fact]
    public void Completing_With_Another_Key_Should_Throw()
    {
        var row = CreateRow();
        row.Submit("csr", "key-1", DateTime.UtcNow);

        Should.Throw<Volo.Abp.BusinessException>(() =>
            row.CompleteIssue("pem", "key-2", "thumb", DateTime.UtcNow, DateTime.UtcNow.AddDays(90), DateTime.UtcNow));
        row.CertificateChainPem.ShouldBeNull();
    }

    [Fact]
    public void Changed_Lan_Address_Should_Clear_Deferral_Unless_Leased()
    {
        var row = CreateRow();
        var now = DateTime.UtcNow;
        row.RecordLanAddress("192.168.1.20");
        row.MarkLanAddressPublished("192.168.1.20", now);
        row.Defer(now.AddHours(1));

        row.RecordLanAddress("192.168.1.30");

        row.NeedsDnsPublish.ShouldBeTrue();
        row.NextAttemptAt.ShouldBeNull();
    }

    /* ----------------------------------------
     * Operasyonel durum (bkz. REST-331 Faz 5/6)
     * ---------------------------------------- */

    private static readonly DateTime Now = new(2026, 9, 19, 12, 0, 0, DateTimeKind.Utc);

    [Fact]
    public void Health_Should_Be_NotEnrolled_Then_Pending_Then_Healthy()
    {
        var row = CreateRow();
        row.EvaluateHealth(Now).ShouldBe(BranchBoxCertificateHealth.NotEnrolled);

        row.Submit("csr", "key-1", Now);
        row.EvaluateHealth(Now).ShouldBe(BranchBoxCertificateHealth.Pending);

        Issue(row, "thumb-1", Now.AddDays(90));
        row.EvaluateHealth(Now).ShouldBe(BranchBoxCertificateHealth.Pending); // kutu henüz etkinleştirmedi

        row.RecordBoxReport("thumb-1", Now.AddDays(90), Now);
        row.EvaluateHealth(Now).ShouldBe(BranchBoxCertificateHealth.Healthy);
    }

    /// <summary>Verilen sertifika bir günden uzun süre etkinleşmediyse müdahale ister.</summary>
    [Fact]
    public void Issued_But_Not_Served_After_Grace_Should_Be_NotActivated()
    {
        var row = CreateRow();
        row.Submit("csr", "key-1", Now);
        Issue(row, "thumb-1", Now.AddDays(90));
        row.RecordBoxReport("elle-kurulmus", Now.AddDays(60), Now);

        row.EvaluateHealth(Now.AddHours(23)).ShouldBe(BranchBoxCertificateHealth.Pending);
        row.EvaluateHealth(Now.AddHours(25)).ShouldBe(BranchBoxCertificateHealth.NotActivated);
    }

    /// <summary>
    /// Süre KUTUNUN SUNDUĞU sertifikadan okunur: bulut yenisini vermiş olsa bile terminaller eskisini
    /// görüyor ve o bitiyor.
    /// </summary>
    [Fact]
    public void Expiry_Should_Be_Read_From_Served_Certificate_And_Outrank_Other_States()
    {
        var row = CreateRow();
        row.Submit("csr", "key-1", Now);
        Issue(row, "thumb-new", Now.AddDays(90));
        row.RecordBoxReport("thumb-old", Now.AddDays(10), Now);

        row.EvaluateHealth(Now).ShouldBe(BranchBoxCertificateHealth.ExpiringSoon);
        row.EvaluateHealth(Now.AddDays(11)).ShouldBe(BranchBoxCertificateHealth.Expired);
    }

    [Fact]
    public void Permanently_Failed_Request_Should_Be_Failed_Unless_Expired()
    {
        var row = CreateRow();
        row.Submit("csr", "key-1", Now);
        row.BeginIssue(Now, TimeSpan.FromMinutes(15));
        row.FailIssue("Certificate:IssuanceFailed:caa", permanent: true, Now);
        row.RecordBoxReport("elle-kurulmus", Now.AddDays(10), Now);

        row.EvaluateHealth(Now).ShouldBe(BranchBoxCertificateHealth.Failed);
        row.EvaluateHealth(Now.AddDays(11)).ShouldBe(BranchBoxCertificateHealth.Expired);
    }

    private static void Issue(BranchBoxLanCertificate row, string thumbprint, DateTime notAfter)
    {
        row.BeginIssue(row.NextAttemptAt ?? Now, TimeSpan.FromMinutes(15));
        row.CompleteIssue("pem", row.CsrPublicKeySha256!, thumbprint, Now, notAfter, Now);
    }

    private static BranchBoxLanCertificate CreateRow()
    {
        var box = new BranchBox(Guid.NewGuid(), Guid.NewGuid(), "Kutu");
        return new BranchBoxLanCertificate(Guid.NewGuid(), box, HostName);
    }

    private static X509Extension San(string name)
    {
        var san = new SubjectAlternativeNameBuilder();
        san.AddDnsName(name);
        return san.Build();
    }
}
