using System.Text;

namespace Restaurant.Shared.Onboarding;

/// <summary>
/// bkz. REST-271 - telefon numaralarını E.164 biçimine (<c>+901234567890</c>) çevirir.
///
/// Aynı numaranın "0532 111 22 33", "(0532) 111-2233", "+90 532 111 22 33" gibi biçimlerde
/// girilmesi kaçınılmaz; tek biçimde saklanmazsa mükerrer kayıt aramak ve SMS göndermek
/// güvenilmez hale gelir. Normalizasyon TEK bir yerde, entity'nin setter'ında yapılır.
///
/// SINIR: tam bir E.164 kütüphanesi değildir - ülke kodu belirtilmemiş numaralar
/// <see cref="DefaultCountryCode"/> ile tamamlanır. Yurt dışı numaralar '+' ile girilmelidir.
/// </summary>
public static class PhoneNumberNormalizer
{
    /// <summary>Ülke kodu verilmemiş numaralar için varsayılan (Türkiye).</summary>
    public const string DefaultCountryCode = "90";

    private const int MinE164Digits = 8;
    private const int MaxE164Digits = 15;

    /// <summary>
    /// Girdiyi E.164'e çevirir. Çevrilemiyorsa <c>false</c> döner - çağıran taraf bunu
    /// kullanıcıya gösterilecek bir doğrulama hatasına dönüştürmelidir.
    /// </summary>
    public static bool TryNormalize(string? value, out string normalized)
    {
        normalized = string.Empty;

        if (string.IsNullOrWhiteSpace(value))
        {
            return false;
        }

        var trimmed = value.Trim();
        var hasPlusPrefix = trimmed.StartsWith('+');

        var digits = ExtractDigits(trimmed);
        if (digits.Length == 0)
        {
            return false;
        }

        string withCountryCode;

        if (hasPlusPrefix)
        {
            withCountryCode = digits;
        }
        else if (digits.StartsWith("00"))
        {
            // Uluslararası arama öneki - '+' ile aynı anlama gelir.
            withCountryCode = digits[2..];
        }
        else if (digits.StartsWith('0'))
        {
            // Ulusal önek: baştaki sıfır atılır, varsayılan ülke kodu eklenir.
            withCountryCode = DefaultCountryCode + digits[1..];
        }
        else if (digits.StartsWith(DefaultCountryCode))
        {
            withCountryCode = digits;
        }
        else
        {
            withCountryCode = DefaultCountryCode + digits;
        }

        if (withCountryCode.Length is < MinE164Digits or > MaxE164Digits)
        {
            return false;
        }

        normalized = "+" + withCountryCode;
        return true;
    }

    private static string ExtractDigits(string value)
    {
        var builder = new StringBuilder(value.Length);

        foreach (var ch in value)
        {
            if (ch >= '0' && ch <= '9')
            {
                builder.Append(ch);
            }
        }

        return builder.ToString();
    }
}
