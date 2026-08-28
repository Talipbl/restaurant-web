using System.ComponentModel.DataAnnotations;
using Volo.Abp.Auditing;

namespace Restaurant.Shared.Dtos
{
    /// <summary>
    /// Yöneticinin başka bir kullanıcı için belirlediği yeni parola. ABP'nin
    /// <c>IdentityUserUpdateDto</c>'sundan FARKLI olarak yalnızca parolayı taşır - rol listesini
    /// veya ConcurrencyStamp'i taşımadığından yanlışlıkla ezme riski yoktur.
    /// </summary>
    public class ResetUserPasswordDto
    {
        /// <summary>
        /// Uzunluk/karmaşıklık kuralları BİLİNÇLİ olarak burada tekrarlanmaz - tek doğruluk kaynağı
        /// ABP'nin kiracı bazında yönetilebilen <c>Abp.Identity.Password.*</c> ayarlarıdır ve
        /// doğrulama IdentityUserManager.AddPasswordAsync içinde yapılır.
        /// </summary>
        [Required]
        [DisableAuditing]
        public string NewPassword { get; set; } = string.Empty;
    }
}
