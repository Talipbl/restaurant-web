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
