namespace Restaurant.Shared.Settings;

/// <summary>
/// bkz. REST-267 - kiracı ilk kurulum (onboarding) akışının durumu ve davet token'ı.
///
/// Neden ayar, neden tablo değil: davet linki zaten kiracının slug subdomain'inde
/// (<c>{slug}.{RootDomain}/onboarding/{token}</c>) olduğu için token doğrulanmadan ÖNCE kiracı
/// çözülmüş oluyor. Yani hash'ten kiracıya GERİ ARAMA yapmamız gerekmiyor - yalnızca mevcut
/// kiracının ayarını okuyup karşılaştırıyoruz. Bu da ayrı bir tabloyu (ve migration'ı) gereksiz
/// kılıyor. Ayrıca durum ayarı her istekte zorlama middleware'i tarafından okunacağı için ayar
/// sisteminin distributed cache'i bize bedava geliyor.
/// </summary>
public static class OnboardingSettings
{
    public const string GroupName = SharedSettings.GroupName + ".Onboarding";

    /// <summary>
    /// <see cref="Restaurant.Shared.Enums.OnboardingStatus"/> değerinin adı. Varsayılan
    /// <c>NotStarted</c> olduğu için, bu özellik devreye alınmadan ÖNCE mevcut kiracılar için
    /// <c>Completed</c> yazılmalıdır (REST-275) - aksi halde hepsi wizard'a kilitlenir.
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
