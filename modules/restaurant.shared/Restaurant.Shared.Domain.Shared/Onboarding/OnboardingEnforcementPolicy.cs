using System;

namespace Restaurant.Shared.Onboarding;

/// <summary>
/// İlk kurulum bitmeden açık kalacak yolları belirler.
/// </summary>
public static class OnboardingEnforcementPolicy
{
    /// <summary>Wizard'ın kendi sayfası ve davet linki.</summary>
    public const string OnboardingPath = "/app/onboarding";

    /// <summary>Onboarding API yolları.</summary>
    public const string OnboardingApiPath = "/api/onboarding";

    /// <summary>
    /// Ön yüzün auth bootstrap'ı. Bu uç kapatılırsa istemci "giriş yapılmamış" sanıp login'e
    /// döner ve wizard hiç render edilemez - FED-160'ta canlı olarak yaşanan tuzak.
    /// </summary>
    public const string ApplicationConfigurationPath = "/api/abp/application-configuration";

    public const string PrivacyAndTermsPath = "/api/shared/tenant-profile/terms";

    /// <summary>Kullanıcı her zaman çıkabilmeli.</summary>
    public const string LogoutPath = "/account/logout";

    /// <summary>
    /// PIN adımı wizard'ın İÇİNDE olduğu için PIN uçları da açık kalmalı; aksi halde
    /// RequirePinSetupMiddleware ile bu middleware birbirini kilitler.
    /// </summary>
    public const string UserPinApiPath = "/api/shared/user-pin";

    private static readonly string[] ExemptPrefixes =
    [
        OnboardingPath,
        OnboardingApiPath,
        ApplicationConfigurationPath,
        PrivacyAndTermsPath,
        LogoutPath,
        UserPinApiPath
    ];

    /// <summary>Zorlamadan muaf yollar. Statik dosyalar zaten endpoint üretmediği için ayrıca elenir.</summary>
    public static bool IsExempt(string? path)
    {
        if (string.IsNullOrEmpty(path))
        {
            return false;
        }

        foreach (var prefix in ExemptPrefixes)
        {
            if (IsUnderPrefix(path, prefix))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// API istekleri yönlendirilemez; istemcinin makine tarafından okunabilir bir yanıta
    /// ihtiyacı var (428 + ONBOARDING_REQUIRED). Sayfa istekleri ise wizard'a yönlendirilir.
    /// </summary>
    public static bool IsApiRequest(string? path)
    {
        return IsUnderPrefix(path, "/api");
    }

    private static bool IsUnderPrefix(string? path, string prefix)
    {
        if (string.IsNullOrEmpty(path))
        {
            return false;
        }

        if (!path.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        // "/api/onboardingsomething" ile "/api/onboarding/x" karışmasın.
        return path.Length == prefix.Length || path[prefix.Length] == '/';
    }
}
