using System;
using System.Globalization;

namespace Restaurant.Shared.MultiTenancy;

public static class TenantHostnameNormalizer
{
    private static readonly IdnMapping IdnMapping = new();

    /// <summary>Geçersiz/boş girdi için boş string döner - format doğrulaması çağıranın işidir.</summary>
    public static string Normalize(string? input)
    {
        if (string.IsNullOrWhiteSpace(input))
        {
            return string.Empty;
        }

        var value = input.Trim();

        if (Uri.TryCreate(value, UriKind.Absolute, out var uri) && !string.IsNullOrEmpty(uri.Host))
        {
            value = uri.Host;
        }
        else
        {
            // Şemasız girişte yol/sorgu dizesi ve port elle ayıklanır.
            value = value.Split('/', '?', '#')[0];
            var colonIndex = value.IndexOf(':');
            if (colonIndex >= 0)
            {
                value = value[..colonIndex];
            }
        }

        value = value.Trim().TrimEnd('.');
        if (value.Length == 0)
        {
            return string.Empty;
        }

        try
        {
            return IdnMapping.GetAscii(value).ToLowerInvariant();
        }
        catch (ArgumentException)
        {
            // IdnMapping'in kabul etmediği bir girdi (zaten punycode, ya da geçersiz) - olduğu gibi
            // döndürülür; asıl format doğrulaması TenantDomainManager'da yapılır.
            return value.ToLowerInvariant();
        }
    }

    /// <summary>Normalize edilmiş bir hostname, kök alan adının kendisi ya da bir alt alanı mı?</summary>
    public static bool IsUnderRootDomain(string hostname, string rootDomain)
    {
        return string.Equals(hostname, rootDomain, StringComparison.OrdinalIgnoreCase)
            || hostname.EndsWith("." + rootDomain, StringComparison.OrdinalIgnoreCase);
    }
}
