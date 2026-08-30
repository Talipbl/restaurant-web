namespace Restaurant.Shared.Onboarding;

/// <summary>bkz. REST-271 - TenantProfile alanlarının azami uzunlukları (EF eşlemesi ve doğrulama tek kaynaktan okur).</summary>
public static class TenantProfileConsts
{
    public const int MaxContactFullNameLength = 128;
    public const int MaxContactTitleLength = 64;
    public const int MaxEmailLength = 256;

    /// <summary>E.164 azami 15 hane + '+' işareti.</summary>
    public const int MaxPhoneLength = 16;

    public const int MaxLegalNameLength = 256;
    public const int MaxTaxOfficeLength = 128;

    /// <summary>TCKN 11 hane, VKN 10 hane.</summary>
    public const int MaxTaxNumberLength = 11;

    /// <summary>MERSİS numarası 16 hanedir.</summary>
    public const int MaxMersisNoLength = 16;

    public const int MaxAddressCountryLength = 64;
    public const int MaxAddressCityLength = 64;
    public const int MaxAddressDistrictLength = 64;
    public const int MaxAddressLineLength = 512;
    public const int MaxAddressPostalCodeLength = 16;

    /// <summary>Sürüm etiketi (ör. "2026-08-01").</summary>
    public const int MaxTermsVersionLength = 32;

    /// <summary>IPv6 dahil; SessionLockAuditLog.IpAddress ile aynı genişlik.</summary>
    public const int MaxIpAddressLength = 64;

    public const int MaxWebsiteLength = 256;
    public const int MaxInstagramHandleLength = 64;
}
