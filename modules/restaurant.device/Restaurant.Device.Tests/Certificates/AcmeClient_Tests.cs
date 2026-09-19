using Microsoft.Extensions.Options;
using Restaurant.Devices.Certificates;
using Restaurant.Devices.Certificates.Acme;
using Shouldly;
using System;
using System.Linq;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Xunit;

namespace Restaurant.Devices.Tests.Certificates;

/// <summary>
/// bkz. REST-331 Faz 4 - ACME istemcisi sahte RFC 8555 sunucusuna karşı. Sunucu imzayı, nonce'u
/// ve TXT değerini istemciden bağımsız doğrular; burada yeşil olan akış otoritenin
/// reddedeceği bir tel biçimi üretmiyordur.
/// </summary>
public class AcmeClient_Tests : IDisposable
{
    private static readonly AcmeTimings NoWait = new(TimeSpan.Zero, TimeSpan.Zero, TimeSpan.FromSeconds(10));

    private readonly TestCertificateAuthority _authority = new();
    private readonly FakeAcmeServer _server;
    private readonly ECDsa _accountKey = ECDsa.Create(ECCurve.NamedCurves.nistP256);
    private readonly ECDsa _boxKey = ECDsa.Create(ECCurve.NamedCurves.nistP256);

    public AcmeClient_Tests()
    {
        _server = new FakeAcmeServer(_authority);
    }

    [Fact]
    public async Task Should_Issue_Certificate_For_Box_Key_Via_Dns01()
    {
        var chain = await IssueAsync();

        var (leaf, intermediates) = BranchBoxCertificateInspector.ParseChain(chain);
        using (leaf)
        {
            intermediates.Count.ShouldBe(1);
            leaf.MatchesHostname(_server.ExpectedHostName).ShouldBeTrue();
            BranchBoxCertificateInspector.PublicKeySha256(leaf)
                .ShouldBe(BranchBoxCertificateInspector.PublicKeySha256(CreatePublicKey(_boxKey)));
        }

        _server.AccountCreations.ShouldBe(1);
        _server.TxtRecords.ShouldBeEmpty();   // doğrulamadan sonra temizlendi
        _server.TxtRemovals.ShouldBe(1);
        _server.Requests.ShouldContain("POST order/1/finalize");
    }

    /// <summary>Sunucu nonce'u reddederse istemci taze nonce ile BİR kez yeniden dener (RFC 8555 §6.5).</summary>
    [Fact]
    public async Task Should_Retry_Once_On_BadNonce()
    {
        _server.RejectNextNonce = true;

        var chain = await IssueAsync();

        chain.ShouldContain("BEGIN CERTIFICATE");
        _server.Requests.Count(x => x == "POST new-account").ShouldBe(2);
    }

    /// <summary>Başarısız doğrulama problem olarak döner ve TXT kaydı yine de silinir.</summary>
    [Fact]
    public async Task Failed_Validation_Should_Surface_Problem_And_Clean_Txt()
    {
        _server.FailValidation = true;

        var problem = await Should.ThrowAsync<AcmeProblemException>(IssueAsync);

        problem.ShortType.ShouldBe("dns");
        _server.TxtRecords.ShouldBeEmpty();
        _server.TxtRemovals.ShouldBe(1);
    }

    /// <summary>Geçerli yetkilendirme yeniden doğrulanmaz; TXT kaydına hiç dokunulmaz.</summary>
    [Fact]
    public async Task Valid_Authorization_Should_Skip_Challenge()
    {
        _server.AuthorizationAlreadyValid = true;

        await IssueAsync();

        _server.TxtRemovals.ShouldBe(0);
        _server.Requests.ShouldNotContain("POST chall/1");
    }

    /// <summary>
    /// Otoritenin adı reddetmesi KALICI (aynı CSR'la tekrar hız sınırını boşa yer); geçici
    /// problemler talebi yeniden kuyruğa sokar.
    /// </summary>
    [Fact]
    public async Task Issuer_Should_Classify_Rejected_Identifier_As_Permanent()
    {
        _server.ExpectedHostName = "baska-bir-ad.box.test.local";
        var issuer = CreateIssuer();

        var failure = await Should.ThrowAsync<BranchBoxCertificateIssueException>(() => issuer.IssueAsync(
            "b-000000000000.box.test.local", CsrDer("b-000000000000.box.test.local"), CancellationToken.None));

        failure.IsPermanent.ShouldBeTrue();
        failure.ErrorCode.ShouldBe(BranchBoxCertificateErrorCodes.IssuanceFailed + ":rejectedIdentifier");
    }

    [Fact]
    public async Task Issuer_Should_Classify_Dns_Failure_As_Transient()
    {
        _server.FailValidation = true;
        var issuer = CreateIssuer();

        var failure = await Should.ThrowAsync<BranchBoxCertificateIssueException>(() => issuer.IssueAsync(
            _server.ExpectedHostName, CsrDer(_server.ExpectedHostName), CancellationToken.None));

        failure.IsPermanent.ShouldBeFalse();
    }

    [Fact]
    public async Task Issuer_Without_Account_Key_Should_Report_Not_Configured()
    {
        var issuer = new AcmeBranchBoxCertificateIssuer(
            new SingleClientFactory(_server), _server, Options.Create(new BranchBoxAcmeOptions()));

        var failure = await Should.ThrowAsync<BranchBoxCertificateIssueException>(() => issuer.IssueAsync(
            _server.ExpectedHostName, CsrDer(_server.ExpectedHostName), CancellationToken.None));

        failure.ErrorCode.ShouldBe(BranchBoxCertificateErrorCodes.IssuerNotConfigured);
        failure.IsPermanent.ShouldBeFalse();
    }

    private Task<string> IssueAsync() =>
        CreateClient().IssueAsync(
            _server.ExpectedHostName, CsrDer(_server.ExpectedHostName), _server, NoWait, CancellationToken.None);

    private AcmeClient CreateClient() =>
        new(new HttpClient(_server, disposeHandler: false), _accountKey, FakeAcmeServer.DirectoryUrl,
            "ops@example.test", (_, _) => Task.CompletedTask);

    private AcmeBranchBoxCertificateIssuer CreateIssuer() =>
        new(new SingleClientFactory(_server), _server, Options.Create(new BranchBoxAcmeOptions
        {
            DirectoryUrl = FakeAcmeServer.DirectoryUrl,
            AccountKeyPem = _accountKey.ExportPkcs8PrivateKeyPem(),
            PropagationDelay = TimeSpan.Zero,
            PollInterval = TimeSpan.Zero
        }));

    private byte[] CsrDer(string hostName)
    {
        var pem = TestCertificateAuthority.CreateCsr(_boxKey, hostName);
        var fields = PemEncoding.Find(pem);
        return Convert.FromBase64String(pem[fields.Base64Data]);
    }

    private static System.Security.Cryptography.X509Certificates.PublicKey CreatePublicKey(ECDsa key) =>
        System.Security.Cryptography.X509Certificates.PublicKey.CreateFromSubjectPublicKeyInfo(
            key.ExportSubjectPublicKeyInfo(), out _);

    public void Dispose()
    {
        _server.Dispose();
        _authority.Dispose();
        _accountKey.Dispose();
        _boxKey.Dispose();
    }

    internal sealed class SingleClientFactory(HttpMessageHandler handler) : IHttpClientFactory
    {
        public HttpClient CreateClient(string name) => new(handler, disposeHandler: false);
    }
}
