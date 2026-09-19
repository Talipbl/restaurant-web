using System;
using System.Net;
using System.Threading;
using System.Threading.Tasks;
using Volo.Abp.DependencyInjection;

namespace Restaurant.Devices.Certificates
{
    /// <summary>bkz. REST-331 Faz 4 - bulut tarafı sertifika yapılandırması (<c>BranchBox:Certificates</c>).</summary>
    public class BranchBoxCertificateOptions
    {
        public const string SectionName = "BranchBox:Certificates";

        /// <summary>
        /// Kutu adlarının alt bölgesi (ör. <c>box.gustoerp.com</c>). Kiracı alan adlarından AYRI bir
        /// bölge olmalı: paylaşılan wildcard reddedildi, her kutu yalnız kendi adını taşır.
        /// Boşsa özellik yapılandırılmamış sayılır ve kutuya ad dönmez.
        /// </summary>
        public string? Zone { get; set; }

        /// <summary>Worker'ın bir talebi tuttuğu kira; ACME DNS-01 yayılımı dakikalar sürebilir.</summary>
        public TimeSpan IssueLease { get; set; } = TimeSpan.FromMinutes(15);

        public bool IsConfigured => !string.IsNullOrWhiteSpace(Zone);
    }

    /// <summary>Verilen sertifika zinciri (PEM, yaprak başta).</summary>
    public sealed record BranchBoxIssuedCertificate(string ChainPem);

    /// <summary>
    /// Verme sırasında oluşan hata. <see cref="IsPermanent"/> ise aynı CSR yeniden denenmez
    /// (ör. otorite adı reddetti); değilse talep geri çekilmeyle yeniden kuyruğa girer.
    /// </summary>
    public class BranchBoxCertificateIssueException : Exception
    {
        public BranchBoxCertificateIssueException(string errorCode, bool isPermanent, string message, Exception? inner = null)
            : base(message, inner)
        {
            ErrorCode = errorCode;
            IsPermanent = isPermanent;
        }

        public string ErrorCode { get; }

        public bool IsPermanent { get; }
    }

    /// <summary>
    /// bkz. REST-331 Faz 4 - CSR'dan sertifika alan otorite. Üretim uygulaması ACME/DNS-01'dir
    /// (<c>Restaurant.Device.Certificates</c>, yalnız bulut); testler sahte bir CA kullanır.
    /// </summary>
    public interface IBranchBoxCertificateIssuer
    {
        Task<BranchBoxIssuedCertificate> IssueAsync(string hostName, byte[] csrDer, CancellationToken cancellationToken);
    }

    /// <summary>bkz. REST-331 Faz 4 - kutu adını özel LAN adresine bağlayan A kaydını yazar.</summary>
    public interface IBranchBoxLanDnsPublisher
    {
        Task PublishAsync(string hostName, IPAddress lanAddress, CancellationToken cancellationToken);
    }

    /// <summary>
    /// Varsayılan: yapılandırılmamış. Kutu hattı ve kiracı bayrağı hazırken otorite kurulmamış bir
    /// ortamda talep kalıcı değil GEÇİCİ başarısız sayılır — yapılandırma tamamlanınca kendiliğinden
    /// sürer.
    /// </summary>
    public class NullBranchBoxCertificateIssuer : IBranchBoxCertificateIssuer, ISingletonDependency
    {
        public Task<BranchBoxIssuedCertificate> IssueAsync(string hostName, byte[] csrDer, CancellationToken cancellationToken) =>
            throw new BranchBoxCertificateIssueException(
                BranchBoxCertificateErrorCodes.IssuerNotConfigured, isPermanent: false,
                "Sertifika otoritesi yapılandırılmamış.");
    }

    public class NullBranchBoxLanDnsPublisher : IBranchBoxLanDnsPublisher, ISingletonDependency
    {
        public Task PublishAsync(string hostName, IPAddress lanAddress, CancellationToken cancellationToken) =>
            throw new BranchBoxCertificateIssueException(
                BranchBoxCertificateErrorCodes.IssuerNotConfigured, isPermanent: false,
                "DNS sağlayıcısı yapılandırılmamış.");
    }
}
