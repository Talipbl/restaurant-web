namespace Restaurant.Shared.Enums
{
    /// <summary>
    /// Parola değişikliklerinin denetim kayıt türü.
    /// SessionLockEventType'tan ayrı tutulur.
    /// </summary>
    public enum UserSecurityEventType
    {
        /// <summary>Kullanıcı kendi parolasını mevcut parolasını doğrulayarak değiştirdi.</summary>
        PasswordChangedBySelf = 1,

        /// <summary>Bir yönetici, başka bir kullanıcının parolasını mevcut parolayı bilmeden belirledi.</summary>
        PasswordResetByAdmin = 2,

        /// <summary>Onboarding sırasında parolanın belirlendiğini gösterir.</summary>
        PasswordSetDuringOnboarding = 3
    }
}
