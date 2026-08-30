using System;
using Restaurant.Shared.Enums;

namespace Restaurant.Shared.Onboarding;

/// <summary>
/// bkz. REST-270 - wizard adımlarının SIRASI.
///
/// Sıra sunucu tarafında zorlanır: istemciye güvenip PIN adımını parola belirlenmeden kabul
/// etmek, davet linkiyle açılmış kısıtlı oturumun parolasız bir hesapta kalıcılaşmasına yol
/// açardı.
///
/// Buna karşılık TAMAMLANMIŞ bir adım her zaman yeniden gönderilebilir - kullanıcı geri dönüp
/// bilgisini düzeltebilmeli ve aynı adımın iki kez gönderilmesi hata üretmemeli (idempotenlik).
/// </summary>
public static class OnboardingStepPolicy
{
    /// <summary>Wizard'ın ilk adımı.</summary>
    public const OnboardingStep FirstStep = OnboardingStep.Password;

    /// <summary>Atlanabilen tek adım: tek şubeli işletmeler için şube kurulumu zorunlu değil.</summary>
    public static bool IsSkippable(OnboardingStep step) => step == OnboardingStep.Branch;

    /// <summary>Bir adım, sıra ona GELDİYSE ya da GEÇTİYSE gönderilebilir.</summary>
    public static bool CanSubmit(OnboardingStep currentStep, OnboardingStep requestedStep)
    {
        return requestedStep <= currentStep;
    }

    /// <summary>
    /// Adım tamamlandıktan sonraki konum. Kullanıcı geri dönüp eski bir adımı düzenlediğinde
    /// ilerleme GERİ ALINMAZ - bu yüzden daima ileri alınır.
    /// </summary>
    public static OnboardingStep Advance(OnboardingStep currentStep, OnboardingStep completedStep)
    {
        var next = Next(completedStep);
        return next > currentStep ? next : currentStep;
    }

    public static OnboardingStep Next(OnboardingStep step)
    {
        return step >= OnboardingStep.Summary ? OnboardingStep.Summary : step + 1;
    }

    public static OnboardingStep Parse(string? value)
    {
        return Enum.TryParse<OnboardingStep>(value, ignoreCase: true, out var parsed)
            ? parsed
            : FirstStep;
    }
}
