using System;

namespace Restaurant.Shared.Onboarding;

/// <summary>
/// bkz. REST-268 - davet linkinin TEK kurulma yeri.
///
/// Token, sorgu dizesinde değil YOL SEGMENTİNDE taşınır: sorgu dizeleri Referer başlığıyla
/// üçüncü taraflara ve sunucu erişim loglarına sızmaya çok daha yatkındır.
///
/// Kiracı, linkin HOSTNAME'inden çözülür (doğrulanmış özel alan adı varsa o, yoksa slug
/// subdomain'i). Bu yüzden linke ASLA <c>?__tenant=</c> eklenmez - eklenmesi, REST-245'teki
/// kiracı sızıntısının aynısını geri getirirdi.
/// </summary>
public static class OnboardingInviteLinkBuilder
{
    public const string PathPrefix = "/onboarding";

    /// <param name="hostname">Kiracının kanonik hostname'i (şema ve yol içermez).</param>
    /// <param name="rawToken">bkz. <see cref="OnboardingInvite.RawToken"/>.</param>
    public static string Build(string hostname, string rawToken)
    {
        if (string.IsNullOrWhiteSpace(hostname))
        {
            throw new ArgumentException("Hostname is required to build an onboarding invite link.", nameof(hostname));
        }

        if (string.IsNullOrWhiteSpace(rawToken))
        {
            throw new ArgumentException("Token is required to build an onboarding invite link.", nameof(rawToken));
        }

        return $"https://{hostname.Trim().Trim('/')}{PathPrefix}/{rawToken}";
    }

    /// <summary>
    /// Kiracının kanonik hostname'i: doğrulanmış birincil özel alan adı varsa o tercih edilir,
    /// yoksa slug subdomain'ine düşülür. CurrentTenantUrlProvider ile AYNI tercih sırası.
    /// </summary>
    public static string ResolveHostname(string? primaryVerifiedHostname, string tenantSlug, string rootDomain)
    {
        if (!string.IsNullOrWhiteSpace(primaryVerifiedHostname))
        {
            return primaryVerifiedHostname.Trim();
        }

        return $"{tenantSlug.Trim()}.{rootDomain.Trim('.', '/')}";
    }
}
