namespace Restaurant.Shared.Enums
{
    /// <summary>
    /// Davet token doğrulama sonucunu belirtir.
    /// Başarısızlık nedenleri ayrı değerlerdir.
    /// </summary>
    public enum OnboardingInviteValidationResult
    {
        Valid = 1,

        /// <summary>Bu kiracı için hiç token üretilmemiş (veya iptal edilmiş).</summary>
        NotIssued = 2,

        /// <summary>Token bu kiracının token'ı değil.</summary>
        Mismatch = 3,

        /// <summary>Token daha önce kullanılmış.</summary>
        AlreadyConsumed = 4,

        /// <summary>Token'ın süresi dolmuş.</summary>
        Expired = 5
    }
}
