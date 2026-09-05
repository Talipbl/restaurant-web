namespace Restaurant.BranchBox.Security;

/// <summary>
/// bkz. REST-307 - kutunun LAN sertifikasının o anki durumu.
///
/// Sertifika kutuda üretilmediği ve bulut tarafından yenilendiği için, uzun süre çevrimdışı
/// kalan bir kutunun sertifikası sessizce eskir. Sessizce eskiyen sertifika, bir sabah şubenin
/// hiçbir terminalinin bağlanamaması demektir — bu yüzden kalan gün sayısı health'te görünür ve
/// eşiğin altına düştüğünde uyarıya döner (alarm tarafı REST-292'ye ait).
/// </summary>
public sealed record BranchBoxCertificateStatus
{
    public required BranchBoxCertificateState State { get; init; }

    public string? Subject { get; init; }

    public DateTime? NotAfterUtc { get; init; }

    /// <summary>Geçerliliğin bitmesine kalan gün; süresi dolmuşsa negatif.</summary>
    public int? DaysUntilExpiry { get; init; }

    public string? Detail { get; init; }

    /// <summary>Terminaller bağlanabiliyor mu — süresi dolmuş sertifika tarayıcıda reddedilir.</summary>
    public bool CanServeTls => State is BranchBoxCertificateState.Valid or BranchBoxCertificateState.ExpiringSoon;

    public static BranchBoxCertificateStatus NotConfigured() => new()
    {
        State = BranchBoxCertificateState.NotConfigured,
        Detail = "Sertifika yolu yapılandırılmadı; kutu TLS veremez."
    };

    public static BranchBoxCertificateStatus Missing(string? detail) => new()
    {
        State = BranchBoxCertificateState.Missing,
        Detail = detail ?? "Sertifika dosyası yok veya okunamıyor."
    };

    public static BranchBoxCertificateStatus Loaded(
        string subject,
        DateTime notAfterUtc,
        DateTime utcNow,
        int warningDays,
        string? detail)
    {
        // Kalan gün AŞAĞI yuvarlanır: "0,9 gün kaldı" 1 gün olarak raporlanmamalı.
        var daysUntilExpiry = (int)Math.Floor((notAfterUtc - utcNow).TotalDays);

        var state = daysUntilExpiry < 0
            ? BranchBoxCertificateState.Expired
            : daysUntilExpiry <= warningDays
                ? BranchBoxCertificateState.ExpiringSoon
                : BranchBoxCertificateState.Valid;

        return new BranchBoxCertificateStatus
        {
            State = state,
            Subject = subject,
            NotAfterUtc = notAfterUtc,
            DaysUntilExpiry = daysUntilExpiry,
            Detail = detail
        };
    }
}

public enum BranchBoxCertificateState
{
    /// <summary>Yapılandırma yok — kutu HTTPS veremez.</summary>
    NotConfigured = 0,

    /// <summary>Yapılandırılmış ama dosya yok/okunamıyor. Senkron sertifikayı indirince düzelir.</summary>
    Missing = 1,

    Valid = 2,

    /// <summary>Yenileme gecikmiş; hâlâ çalışıyor ama müdahale gerekiyor.</summary>
    ExpiringSoon = 3,

    /// <summary>Süresi dolmuş: tarayıcılar reddeder, şube fiilen durur.</summary>
    Expired = 4
}
