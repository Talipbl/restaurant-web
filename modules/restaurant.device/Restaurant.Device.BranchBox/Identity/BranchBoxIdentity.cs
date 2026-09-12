using System;

namespace Restaurant.Devices.Identity;

/// <summary>Kutunun sürüm dizinleri dışında saklanan kalıcı bulut kimliği.</summary>
public sealed class BranchBoxIdentity
{
    public const int CurrentFormatVersion = 1;

    public int FormatVersion { get; init; } = CurrentFormatVersion;

    public Guid BoxId { get; init; }

    public Guid TenantId { get; init; }

    public Guid OrganizationUnitId { get; init; }

    public string Credential { get; init; } = string.Empty;

    public DateTime ProvisionedAt { get; init; }

    public DateTime? RevokedAt { get; init; }

    public bool IsRevoked => RevokedAt.HasValue;

    /// <summary>
    /// bkz. REST-319 - kutu provizyonlandı ama şubenin yazma otoritesi HENÜZ kutuda değil:
    /// başlangıç paketi uygulanıp doğrulanmadan satış açılmaz.
    ///
    /// <para>
    /// Alan bilinçli olarak <b>olumsuz</b> adlandırıldı ("aktivasyon bekliyor mu"), çünkü
    /// <c>bool</c>'un varsayılanı <c>false</c>'tur: bu alanı hiç tanımayan ESKİ bir kimlik
    /// dosyası okunduğunda <c>false</c> gelir ve doğru anlamı verir — eski davranışla
    /// provizyonlanmış kutu zaten aktifti. <c>IsActivated</c> denseydi aynı dosya kutuyu
    /// sessizce "aktive edilmemiş" sayardı.
    /// </para>
    /// </summary>
    public bool ActivationPending { get; init; }
}
