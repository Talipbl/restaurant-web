using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace Restaurant.Shared.MultiTenancy;

public static class TenantSlugGenerator
{
    public const int MinLength = 3;
    public const int MaxLength = 63;

    public static readonly IReadOnlyCollection<string> DefaultReservedSlugs = new[]
    {
        "www", "api", "admin", "app", "auth", "login", "static", "cdn", "mail", "smtp", "ftp",
        "host", "tenant", "status", "help", "support", "blog", "docs", "assets", "id", "sso"
    };

    private static readonly Dictionary<char, string> TurkishTransliterationMap = new()
    {
        ['ı'] = "i", ['İ'] = "i",
        ['ş'] = "s", ['Ş'] = "s",
        ['ğ'] = "g", ['Ğ'] = "g",
        ['ü'] = "u", ['Ü'] = "u",
        ['ö'] = "o", ['Ö'] = "o",
        ['ç'] = "c", ['Ç'] = "c"
    };

    private static readonly Regex ValidSlugFormat = new("^[a-z0-9]+(-[a-z0-9]+)*$", RegexOptions.Compiled);
    private static readonly Regex NonAlphanumericRun = new("[^a-z0-9]+", RegexOptions.Compiled);

    /// <summary>
    /// Bir görünen addan aday bir slug üretir. Sonuç format açısından geçerli olmayabilir
    /// (ör. tamamı Latin olmayan alfabeden bir isim boş slug üretebilir) - <see cref="IsValidFormat"/>
    /// ile ayrıca doğrulanmalıdır.
    /// </summary>
    public static string Slugify(string displayName)
    {
        if (string.IsNullOrWhiteSpace(displayName))
        {
            return string.Empty;
        }

        var transliterated = new StringBuilder(displayName.Length);
        foreach (var ch in displayName)
        {
            transliterated.Append(TurkishTransliterationMap.TryGetValue(ch, out var replacement) ? replacement : ch.ToString());
        }

        // Kalan diyakritikleri (Türkçe dışı aksanlı Latin harfler dahil) ayrıştırıp at.
        var normalized = transliterated.ToString().Normalize(NormalizationForm.FormD);
        var withoutDiacritics = new StringBuilder(normalized.Length);
        foreach (var ch in normalized)
        {
            if (CharUnicodeInfo.GetUnicodeCategory(ch) != UnicodeCategory.NonSpacingMark)
            {
                withoutDiacritics.Append(ch);
            }
        }

        var lowered = withoutDiacritics.ToString().ToLowerInvariant();
        var slug = NonAlphanumericRun.Replace(lowered, "-").Trim('-');

        return slug.Length > MaxLength ? slug[..MaxLength].Trim('-') : slug;
    }

    public static bool IsValidFormat(string? slug) =>
        !string.IsNullOrEmpty(slug)
        && slug.Length >= MinLength
        && slug.Length <= MaxLength
        && ValidSlugFormat.IsMatch(slug);

    public static bool IsReserved(string slug, IEnumerable<string>? additionalReservedSlugs = null)
    {
        if (string.IsNullOrEmpty(slug))
        {
            return false;
        }

        if (DefaultReservedSlugs.Contains(slug, StringComparer.OrdinalIgnoreCase))
        {
            return true;
        }

        return additionalReservedSlugs?.Contains(slug, StringComparer.OrdinalIgnoreCase) ?? false;
    }

    /// <summary>
    /// Bir slug çakışıyorsa sıradaki adayı üretir (yildiz-restoran -> yildiz-restoran-2 -> ...).
    /// </summary>
    public static string AppendCollisionSuffix(string slug, int attempt)
    {
        if (attempt < 2)
        {
            throw new ArgumentOutOfRangeException(nameof(attempt), attempt, "Çakışma numaralandırması 2'den başlar.");
        }

        var suffix = "-" + attempt.ToString(CultureInfo.InvariantCulture);
        var maxBaseLength = MaxLength - suffix.Length;
        var baseSlug = slug.Length > maxBaseLength ? slug[..maxBaseLength].Trim('-') : slug;

        return baseSlug + suffix;
    }
}
