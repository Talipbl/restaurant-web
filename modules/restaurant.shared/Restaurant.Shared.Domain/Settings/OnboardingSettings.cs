namespace Restaurant.Shared.Settings;

/// <summary>
/// <see cref="Enums.OnboardingStatus"/> ve <see cref="Enums.OnboardingStep"/> değerlerini saklamak için kullanılan ayarların adlarını tutar.
/// </summary>
public static class OnboardingSettings
{
    public const string GroupName = SharedSettings.GroupName + ".Onboarding";

    /// <summary>
    /// <see cref="Enums.OnboardingStatus"/> değerinin adı. Varsayılan
    /// <c>NotStarted</c> olduğu için, bu özellik devreye alınmadan ÖNCE mevcut kiracılar için
    /// <c>Completed</c> yazılmalıdır. Aksi halde hepsi wizard'a kilitlenir.
    /// </summary>
    public const string Status = GroupName + ".Status";

    /// <summary><see cref="Restaurant.Shared.Enums.OnboardingStep"/> değerinin adı.</summary>
    public const string CurrentStep = GroupName + ".CurrentStep";

    /// <summary>Davet token'ının SHA-256 hash'i (Base64). Ham token hiçbir yerde saklanmaz.</summary>
    public const string InviteTokenHash = GroupName + ".InviteTokenHash";

    /// <summary>Round-trip ("O") biçiminde son geçerlilik anı. bkz. OnboardingTokenManager - zaman karşılaştırması daima Clock.Now üzerinden yapılır.</summary>
    public const string InviteExpiresAt = GroupName + ".InviteExpiresAt";

    /// <summary>Round-trip ("O") biçiminde tüketilme anı. Dolu ise token tek kullanımını harcamıştır.</summary>
    public const string InviteConsumedAt = GroupName + ".InviteConsumedAt";
}
