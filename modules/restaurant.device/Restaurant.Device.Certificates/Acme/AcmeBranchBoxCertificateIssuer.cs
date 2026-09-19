using Microsoft.Extensions.Options;
using System;
using System.Net.Http;
using System.Security.Cryptography;
using System.Threading;
using System.Threading.Tasks;
using Volo.Abp.DependencyInjection;

namespace Restaurant.Devices.Certificates.Acme
{
    /// <summary>
    /// bkz. REST-331 Faz 4 - kutu sertifikasını ACME (DNS-01) ile alır. Hata sınıflandırması
    /// talebin kaderini belirler: otoritenin adı ya da CSR'ı reddetmesi KALICIDIR (aynı CSR ile
    /// tekrar denemek hız sınırını boşa yer); ağ, DNS yayılımı ve hız sınırı GEÇİCİDİR.
    /// </summary>
    [ExposeServices(typeof(IBranchBoxCertificateIssuer))]
    [Dependency(ReplaceServices = true)]
    public class AcmeBranchBoxCertificateIssuer : IBranchBoxCertificateIssuer, ITransientDependency
    {
        public const string HttpClientName = "BranchBoxAcme";

        /// <summary>Aynı CSR ile yeniden denemenin anlamsız olduğu ACME hata türleri.</summary>
        private static readonly string[] PermanentProblems =
        {
            "rejectedIdentifier", "caa", "badCSR", "malformed", "unsupportedIdentifier", "badSignatureAlgorithm"
        };

        private readonly IHttpClientFactory _httpClientFactory;
        private readonly IAcmeDnsChallengeHandler _dns;
        private readonly BranchBoxAcmeOptions _options;

        public AcmeBranchBoxCertificateIssuer(
            IHttpClientFactory httpClientFactory,
            IAcmeDnsChallengeHandler dns,
            IOptions<BranchBoxAcmeOptions> options)
        {
            _httpClientFactory = httpClientFactory;
            _dns = dns;
            _options = options.Value;
        }

        public async Task<BranchBoxIssuedCertificate> IssueAsync(string hostName, byte[] csrDer, CancellationToken cancellationToken)
        {
            if (!_options.IsConfigured)
            {
                throw new BranchBoxCertificateIssueException(
                    BranchBoxCertificateErrorCodes.IssuerNotConfigured, isPermanent: false,
                    "ACME hesabı yapılandırılmamış.");
            }

            using var accountKey = ECDsa.Create();
            accountKey.ImportFromPem(_options.AccountKeyPem);

            var client = new AcmeClient(
                _httpClientFactory.CreateClient(HttpClientName), accountKey, _options.DirectoryUrl, _options.ContactEmail);

            try
            {
                var chain = await client.IssueAsync(
                    hostName,
                    csrDer,
                    _dns,
                    new AcmeTimings(_options.PropagationDelay, _options.PollInterval, _options.PollTimeout),
                    cancellationToken);

                return new BranchBoxIssuedCertificate(chain);
            }
            catch (AcmeProblemException ex)
            {
                var permanent = Array.IndexOf(PermanentProblems, ex.ShortType) >= 0;
                throw new BranchBoxCertificateIssueException(
                    BranchBoxCertificateErrorCodes.IssuanceFailed + ":" + (ex.ShortType ?? ex.StatusCode.ToString()),
                    permanent,
                    ex.Message,
                    ex);
            }
        }
    }
}
