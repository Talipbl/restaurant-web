using System;
using System.ComponentModel.DataAnnotations;

namespace Restaurant.Sync.Dtos
{
    /// <summary>
    /// bkz. REST-322 - kiracının verdiği geçiş onayının görünümü. Sır taşımaz; yalnız kim,
    /// ne zaman, hangi kutu için izin verdiğini ve onayın hangi aşamada olduğunu söyler.
    /// </summary>
    public class CutoverAuthorizationDto
    {
        public Guid Id { get; set; }

        public Guid OrganizationUnitId { get; set; }

        public Guid BranchBoxId { get; set; }

        public Guid ApprovedByUserId { get; set; }

        public DateTime ApprovedAt { get; set; }

        /// <summary>
        /// Onayın YENİ geçiş başlatma süresi. Pakete bağlandıktan sonra süre tüketimi
        /// engellemez — aksi hâlde kilitli şube + süresi dolmuş onay bir kilitlenme olurdu.
        /// </summary>
        public DateTime ExpiresAt { get; set; }

        public Guid? BoundPackageId { get; set; }

        public DateTime? BoundAt { get; set; }

        /// <summary>Dolu ise onay kullanılmış, yani aktivasyon yapılmıştır.</summary>
        public DateTime? ConsumedAt { get; set; }

        public DateTime? RevokedAt { get; set; }

        public string? RevokeReason { get; set; }

        /// <summary>Onay hâlâ bir geçişe hizmet edebiliyor mu (tüketilmemiş ve geri alınmamış).</summary>
        public bool IsOpen { get; set; }
    }

    /// <summary>
    /// Onay isteği. Şube AÇIKÇA gönderilmez: kutunun kaydından okunur, aksi hâlde erişilebilir
    /// bir şube adı verilerek başka şubenin kutusuna onay üretilebilirdi.
    /// </summary>
    public class ApproveCutoverDto
    {
        [Required]
        public Guid BoxId { get; set; }
    }

    /// <summary>Onayın geri alınması; gerekçe zorunludur.</summary>
    public class RevokeCutoverApprovalDto
    {
        [Required]
        [StringLength(512)]
        public string Reason { get; set; } = string.Empty;
    }

    /// <summary>bkz. REST-322 - host'un aktivasyon isteği; kiracı onayı bu yolda tüketilir.</summary>
    public class ActivateBranchBoxDto
    {
        [Required]
        public Guid BoxId { get; set; }
    }
}
