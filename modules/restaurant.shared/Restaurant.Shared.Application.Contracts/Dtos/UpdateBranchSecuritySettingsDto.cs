using System.ComponentModel.DataAnnotations;

namespace Restaurant.Shared.Dtos
{
    public class UpdateBranchSecuritySettingsDto
    {
        /// <summary>
        /// Şubenin güvenlik ayarları için kullanılacak olan inaktivite kilitleme zaman aşımı süresi (dakika cinsinden).
        /// </summary>
        [Range(1, 120)]
        public int InactivityLockTimeoutMinutes { get; set; }
    }
}
