namespace Restaurant.Shared.Onboarding;

/// <summary>
/// bkz. REST-269 - zorlama middleware'inin açma/kapama anahtarı. <c>App:Onboarding</c>
/// bölümünden bağlanır.
///
/// NEDEN VARSAYILAN KAPALI: <c>Shared.Onboarding.Status</c> ayarının varsayılanı
/// <c>NotStarted</c>. Bu özellik açıkken devreye alınırsa, henüz REST-275 seed'i çalışmamış bir
/// ortamda MEVCUT TÜM KİRACILAR wizard'a kilitlenir. Doğru devreye alma sırası: önce seed,
/// sonra bu anahtar. Ayrıca wizard arayüzü (FED-174) yayına girmeden açılırsa kullanıcılar var
/// olmayan bir sayfaya yönlendirilir.
/// </summary>
public class OnboardingEnforcementOptions
{
    public const string SectionName = "App:Onboarding";

    public bool EnforcementEnabled { get; set; }
}
