using Restaurant.Devices.Certificates;
using System;
using System.ComponentModel.DataAnnotations;
using Volo.Abp.Auditing;

namespace Restaurant.Devices.Dtos
{
    /// <summary>
    /// bkz. REST-331 Faz 4 - kutunun LAN sertifikası çağrısı. Tek uç: kutu adını öğrenir, çalışan
    /// sertifikasını ve LAN adresini bildirir, gerekiyorsa CSR gönderir ve verilmiş sertifikayı
    /// alır. Özel anahtar hiçbir alanda taşınmaz.
    /// </summary>
    public class BranchBoxCertificateExchangeRequestDto
    {
        [Required]
        public Guid BoxId { get; set; }

        [Required]
        [DisableAuditing]
        public string Credential { get; set; } = null!;

        public int ProtocolVersion { get; set; }

        /// <summary>Kutunun özel IPv4 adresi; A kaydı buna yazılır.</summary>
        [StringLength(BranchBoxCertificateConsts.MaxLanAddressLength)]
        public string? LanAddress { get; set; }

        /// <summary>Kutuda şu an sunulan sertifikanın parmak izi (yönetilen ya da elle kurulmuş).</summary>
        [StringLength(BranchBoxCertificateConsts.MaxThumbprintLength)]
        public string? CurrentThumbprint { get; set; }

        public DateTime? CurrentNotAfter { get; set; }

        /// <summary>Yeni anahtarın CSR'ı (PEM); yalnız yenileme gerektiğinde gönderilir.</summary>
        [StringLength(BranchBoxCertificateConsts.MaxCsrLength)]
        public string? CsrPem { get; set; }
    }

    /* ========================================
     * OKUMA UÇLARI (bkz. REST-331 Faz 5/6)
     * ======================================== */

    /// <summary>
    /// Kiracının gördüğü sertifika özeti. Terminallerin bağlanacağı ad buradan okunur (kanal
    /// açılınca kutu opak ada geçer). CSR ve zincir taşınmaz; kiracının işine yaramaz.
    /// </summary>
    public class BranchBoxCertificateSummaryDto
    {
        public Guid BranchBoxId { get; set; }

        public string HostName { get; set; } = null!;

        public string? LanAddress { get; set; }

        public BranchBoxCertificateHealth Health { get; set; }

        /// <summary>Kutunun şu an sunduğu sertifikanın bitişi.</summary>
        public DateTime? ReportedNotAfter { get; set; }

        public string? ErrorCode { get; set; }
    }

    /// <summary>Host'un filo görünümündeki satır: teşhis için talep ve yayın ayrıntısı da taşır.</summary>
    public class HostBranchBoxCertificateDto : BranchBoxCertificateSummaryDto
    {
        public Guid? TenantId { get; set; }

        public Guid OrganizationUnitId { get; set; }

        public string? PublishedLanAddress { get; set; }

        public DateTime? LanAddressPublishedAt { get; set; }

        public BranchBoxCertificateRequestStatus? RequestStatus { get; set; }

        public DateTime? RequestedAt { get; set; }

        public int Attempts { get; set; }

        public DateTime? NextAttemptAt { get; set; }

        /// <summary>Bulutun verdiği son sertifika.</summary>
        public string? Thumbprint { get; set; }

        public DateTime? NotAfter { get; set; }

        public DateTime? IssuedAt { get; set; }

        /// <summary>Kutunun sunduğu sertifika (etkinleşmişse <see cref="Thumbprint"/> ile aynı).</summary>
        public string? ReportedThumbprint { get; set; }

        public DateTime? ReportedAt { get; set; }
    }

    public class GetHostBranchBoxCertificatesDto : Volo.Abp.Application.Dtos.PagedResultRequestDto
    {
        public Guid? TenantId { get; set; }

        /// <summary>Yalnız müdahale isteyenler: <c>NotActivated</c>, <c>ExpiringSoon</c>, <c>Failed</c>, <c>Expired</c>.</summary>
        public bool OnlyProblems { get; set; }
    }

    public class BranchBoxCertificateExchangeResponseDto
    {
        public bool Accepted { get; set; }

        public bool IsRevoked { get; set; }

        public int ProtocolVersion { get; set; }

        /// <summary>Kiracıda kapalı ya da bulutta yapılandırılmamış; kutu mevcut sertifikasıyla devam eder.</summary>
        public bool IsEnabled { get; set; }

        public DateTime ServerTime { get; set; }

        /// <summary>Kutunun kalıcı opak adı; sertifikanın tek adı budur.</summary>
        public string? HostName { get; set; }

        /// <summary>Kutunun son CSR'ının durumu (hiç göndermediyse null).</summary>
        public BranchBoxCertificateRequestStatus? RequestStatus { get; set; }

        /// <summary>
        /// Son CSR'ın genel anahtar özeti. Kutu, elindeki bekleyen anahtar bu değilse (ör. cevap
        /// kayboldu, anahtar yeniden üretildi) CSR'ı yeniden gönderir.
        /// </summary>
        public string? RequestPublicKeySha256 { get; set; }

        /// <summary>Talebin ya da bu çağrının hata kodu (ör. CSR reddi).</summary>
        public string? ErrorCode { get; set; }

        /// <summary>Son CSR için verilmiş zincir (PEM, yaprak başta); yalnız <c>Issued</c> durumunda dolu.</summary>
        public string? CertificateChainPem { get; set; }

        public string? Thumbprint { get; set; }

        public DateTime? NotAfter { get; set; }
    }
}
