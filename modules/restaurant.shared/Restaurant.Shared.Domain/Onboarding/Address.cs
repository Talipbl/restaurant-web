using System;
using System.Collections.Generic;
using Volo.Abp.Domain.Values;

namespace Restaurant.Shared.Onboarding;

/// <summary>
/// bkz. REST-271 - bir işletme/fatura adresi.
///
/// Alanlar NULL yerine boş dizge tutar ve "adres yok" durumu <see cref="IsEmpty"/> ile ifade
/// edilir. Sebebi EF'e özgü: bir owned type'ı OPSİYONEL (nullable navigation) yapmak, tüm
/// sütunları nullable olduğunda EF Core'un "satır var mı yok mu" ayrımını yapamamasına ve
/// eşleme hatasına yol açar. Bu yüzden iki adres de daima var; boşluk veriyle ifade edilir.
/// Dışarıya karşı davranış değişmez - bkz. <see cref="TenantProfile.EffectiveBillingAddress"/>.
/// </summary>
public class Address : ValueObject
{
    public string Country { get; private set; } = string.Empty;

    public string City { get; private set; } = string.Empty;

    public string District { get; private set; } = string.Empty;

    /// <summary>Açık adres (sokak, kapı no vb.).</summary>
    public string Line { get; private set; } = string.Empty;

    public string PostalCode { get; private set; } = string.Empty;

    /// <summary>EF için.</summary>
    private Address()
    {
    }

    public Address(string? country, string? city, string? district, string? line, string? postalCode)
    {
        Country = Normalize(country);
        City = Normalize(city);
        District = Normalize(district);
        Line = Normalize(line);
        PostalCode = Normalize(postalCode);
    }

    public static Address Empty => new(null, null, null, null, null);

    public bool IsEmpty =>
        Country.Length == 0 &&
        City.Length == 0 &&
        District.Length == 0 &&
        Line.Length == 0 &&
        PostalCode.Length == 0;

    /// <summary>Fatura kesilebilmesi için gereken asgari doluluk (posta kodu ve ülke şart değil).</summary>
    public bool IsComplete =>
        City.Length > 0 &&
        District.Length > 0 &&
        Line.Length > 0;

    private static string Normalize(string? value)
    {
        return value?.Trim() ?? string.Empty;
    }

    protected override IEnumerable<object> GetAtomicValues()
    {
        yield return Country;
        yield return City;
        yield return District;
        yield return Line;
        yield return PostalCode;
    }

    /// <summary>
    /// Eşitlik BURADA açıkça tanımlanıyor, ValueObject tabanına bırakılmıyor: aynı alanlara sahip
    /// iki Address örneğinin taban sınıfın Equals'ı ile eşit ÇIKMADIĞI ölçüldü (bkz.
    /// TenantProfile_Tests.Two_Addresses_With_The_Same_Values_Should_Be_Equal). Adres eşitliği
    /// "fatura adresi işletme adresiyle aynı mı" gibi kararların temeli olduğu için tahmine
    /// bırakılamaz.
    /// </summary>
    public override bool Equals(object? obj)
    {
        if (obj is not Address other)
        {
            return false;
        }

        return Country == other.Country &&
               City == other.City &&
               District == other.District &&
               Line == other.Line &&
               PostalCode == other.PostalCode;
    }

    public override int GetHashCode()
    {
        return HashCode.Combine(Country, City, District, Line, PostalCode);
    }

    public static bool operator ==(Address? left, Address? right)
    {
        return left?.Equals(right) ?? right is null;
    }

    public static bool operator !=(Address? left, Address? right)
    {
        return !(left == right);
    }
}
