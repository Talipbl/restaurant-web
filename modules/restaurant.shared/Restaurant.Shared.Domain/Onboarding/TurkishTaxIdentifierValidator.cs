using System;

namespace Restaurant.Shared.Onboarding;

/// <summary>
/// bkz. REST-271 - vergi kimliğinin ALGORİTMİK doğrulaması. Hane sayısını saymak yetmez:
/// yazım hatası yapılmış bir numara doğru uzunlukta olur ama sağlama basamağını tutturamaz;
/// bunu ilk girişte yakalamak, fatura kesileceği ana bırakmaktan çok daha ucuzdur.
///
/// Bu doğrulama numaranın GERÇEKTEN kayıtlı olduğunu göstermez, yalnızca biçimsel olarak
/// tutarlı olduğunu gösterir.
/// </summary>
public static class TurkishTaxIdentifierValidator
{
    public const int TcknLength = 11;
    public const int VknLength = 10;

    /// <summary>T.C. Kimlik Numarası (şahıs şirketleri için).</summary>
    public static bool IsValidTckn(string? value)
    {
        if (!TryGetDigits(value, TcknLength, out var digits))
        {
            return false;
        }

        // İlk hane sıfır olamaz.
        if (digits[0] == 0)
        {
            return false;
        }

        var oddSum = digits[0] + digits[2] + digits[4] + digits[6] + digits[8];
        var evenSum = digits[1] + digits[3] + digits[5] + digits[7];

        var tenthDigit = ((oddSum * 7) - evenSum) % 10;
        if (tenthDigit < 0)
        {
            tenthDigit += 10;
        }

        if (tenthDigit != digits[9])
        {
            return false;
        }

        var firstTenSum = 0;
        for (var i = 0; i < 10; i++)
        {
            firstTenSum += digits[i];
        }

        return firstTenSum % 10 == digits[10];
    }

    /// <summary>Vergi Kimlik Numarası (tüzel kişilikler için).</summary>
    public static bool IsValidVkn(string? value)
    {
        if (!TryGetDigits(value, VknLength, out var digits))
        {
            return false;
        }

        var sum = 0;
        for (var i = 0; i < 9; i++)
        {
            var tmp = (digits[i] + (9 - i)) % 10;

            // tmp yalnızca 0 veya 9 iken 9'a bölünebildiği için, aşağıdaki modulo başka bir
            // durumda beklenmedik şekilde 0 üretmez.
            sum += tmp == 9 ? tmp : (tmp * (1 << (9 - i))) % 9;
        }

        var checkDigit = (10 - (sum % 10)) % 10;

        return checkDigit == digits[9];
    }

    /// <summary>Tüzel kişilik tipine göre doğru doğrulayıcıyı seçer.</summary>
    public static bool IsValidFor(Enums.LegalEntityType legalEntityType, string? value)
    {
        return legalEntityType == Enums.LegalEntityType.SoleProprietorship
            ? IsValidTckn(value)
            : IsValidVkn(value);
    }

    private static bool TryGetDigits(string? value, int expectedLength, out int[] digits)
    {
        digits = Array.Empty<int>();

        if (value == null || value.Length != expectedLength)
        {
            return false;
        }

        var result = new int[expectedLength];
        for (var i = 0; i < expectedLength; i++)
        {
            var ch = value[i];
            if (ch < '0' || ch > '9')
            {
                return false;
            }

            result[i] = ch - '0';
        }

        digits = result;
        return true;
    }
}
