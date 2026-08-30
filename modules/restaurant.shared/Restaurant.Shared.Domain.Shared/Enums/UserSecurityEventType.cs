namespace Restaurant.Shared.Enums
{
    /// <summary>
    /// Parola olaylarının denetim kaydı türü. SessionLockEventType'tan (REST-234) BİLİNÇLİ olarak
    /// ayrıdır: o, terminal başındaki kilit/açma davranışını izler; bu ise kimlik bilgisi
    /// değişikliklerini izler - ayrı sorgu deseni, ayrı izin, ayrı saklama süresi beklentisi.
    /// </summary>
    public enum UserSecurityEventType
    {
        /// <summary>Kullanıcı kendi parolasını mevcut parolasını doğrulayarak değiştirdi.</summary>
        PasswordChangedBySelf = 1,

        /// <summary>Bir yönetici, başka bir kullanıcının parolasını mevcut parolayı bilmeden belirledi.</summary>
        PasswordResetByAdmin = 2,

        /// <summary>
        /// bkz. REST-270 - kullanıcı ilk kurulum wizard'ında parolasını belirledi. Mevcut parola
        /// sorulmaz; yetki, davet linkiyle açılmış kısıtlı oturumdan gelir.
        /// </summary>
        PasswordSetDuringOnboarding = 3
    }
}
