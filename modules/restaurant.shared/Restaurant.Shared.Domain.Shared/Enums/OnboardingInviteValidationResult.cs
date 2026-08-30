namespace Restaurant.Shared.Enums
{
    /// <summary>
    /// bkz. REST-267 - davet token'ı doğrulamasının sonucu.
    ///
    /// Başarısızlık nedenleri AYRI değerler olarak dönüyor ki çağıran taraf (REST-269) denetim
    /// kaydına gerçek nedeni yazabilsin. Ancak KULLANICIYA gösterilen mesaj her başarısızlık için
    /// AYNI olmalıdır - aksi halde geçerli bir kiracıda token'ın var olup olmadığı dışarıdan
    /// anlaşılır (enumeration).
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
