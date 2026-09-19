using Restaurant.Devices.Certificates;
using System;
using System.Collections.Concurrent;
using System.Net;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Threading;
using System.Threading.Tasks;

namespace Restaurant.Devices.Tests;

/// <summary>
/// bkz. REST-331 Faz 4 - ACME yerine geçen sahte otorite ve DNS. CSR'dan GERÇEK bir sertifika
/// üretir (kendi CA'sıyla imzalı), böylece anahtar eşleştirme ve zincir çözme gerçekten sınanır.
/// </summary>
public sealed class TestCertificateAuthority : IBranchBoxCertificateIssuer, IBranchBoxLanDnsPublisher, IDisposable
{
    private readonly ECDsa _caKey = ECDsa.Create(ECCurve.NamedCurves.nistP256);

    public TestCertificateAuthority()
    {
        var request = new CertificateRequest("CN=Test Box CA", _caKey, HashAlgorithmName.SHA256);
        request.CertificateExtensions.Add(new X509BasicConstraintsExtension(true, false, 0, true));
        Root = request.CreateSelfSigned(DateTimeOffset.UtcNow.AddDays(-1), DateTimeOffset.UtcNow.AddYears(1));
    }

    public X509Certificate2 Root { get; }

    public ConcurrentDictionary<string, IPAddress> PublishedRecords { get; } = new();

    public int IssueCount { get; private set; }

    /// <summary>Bir sonraki vermede atılacak istisna.</summary>
    public Exception? FailNext { get; set; }

    /// <summary>Sertifikayı CSR'daki değil BAŞKA bir anahtara ver (bozuk otorite).</summary>
    public bool IssueForForeignKey { get; set; }

    /// <summary>Verme sırasında çalışacak kanca (ör. arada yeni CSR gönder).</summary>
    public Func<Task>? OnIssue { get; set; }

    public async Task<BranchBoxIssuedCertificate> IssueAsync(string hostName, byte[] csrDer, CancellationToken cancellationToken)
    {
        IssueCount++;

        if (OnIssue != null)
        {
            await OnIssue();
        }

        if (FailNext is { } failure)
        {
            FailNext = null;
            throw failure;
        }

        var request = CertificateRequest.LoadSigningRequest(
            csrDer, HashAlgorithmName.SHA256, CertificateRequestLoadOptions.UnsafeLoadCertificateExtensions);

        using var foreignKey = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        if (IssueForForeignKey)
        {
            var foreign = new CertificateRequest(request.SubjectName, foreignKey, HashAlgorithmName.SHA256);
            foreach (var extension in request.CertificateExtensions)
            {
                foreign.CertificateExtensions.Add(extension);
            }

            request = foreign;
        }

        return new BranchBoxIssuedCertificate(Issue(request, DateTimeOffset.UtcNow.AddDays(90)));
    }

    /// <summary>İstenen bitiş tarihiyle zincir (yaprak + CA) üretir.</summary>
    public string Issue(CertificateRequest request, DateTimeOffset notAfter)
    {
        using var leaf = request.Create(
            Root.SubjectName,
            X509SignatureGenerator.CreateForECDsa(_caKey),
            DateTimeOffset.UtcNow.AddMinutes(-5),
            notAfter,
            RandomNumberGenerator.GetBytes(12));

        return leaf.ExportCertificatePem() + "\n" + Root.ExportCertificatePem() + "\n";
    }

    public Task PublishAsync(string hostName, IPAddress lanAddress, CancellationToken cancellationToken)
    {
        PublishedRecords[hostName] = lanAddress;
        return Task.CompletedTask;
    }

    /// <summary>Verilen host adı için ECDSA P-256 CSR (PEM).</summary>
    public static string CreateCsr(ECDsa key, params string[] dnsNames)
    {
        var request = new CertificateRequest("CN=" + dnsNames[0], key, HashAlgorithmName.SHA256);
        var san = new SubjectAlternativeNameBuilder();
        foreach (var name in dnsNames)
        {
            san.AddDnsName(name);
        }

        request.CertificateExtensions.Add(san.Build());
        return request.CreateSigningRequestPem();
    }

    public void Dispose()
    {
        Root.Dispose();
        _caKey.Dispose();
    }
}
