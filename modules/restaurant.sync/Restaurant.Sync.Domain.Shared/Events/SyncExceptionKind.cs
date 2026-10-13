namespace Restaurant.Sync.Events;

/// <summary>
/// Senkron hata kaydının türü. Komut yolunun reddi ile olay yolunun mutabakat işaretleri aynı kayıtta
/// tutulur; mutabakat ekranı tek kaynaktan okur.
/// </summary>
public enum SyncExceptionKind
{
    /// <summary>Komut yolunda replay reddi.</summary>
    CommandRejection = 0,

    /// <summary>Olayda boş olamayan ve varsayılanı olmayan bir alan eksik; akış bekletildi.</summary>
    FieldMissing = 1,

    /// <summary>Olaydaki kullanıcı bulutta pasif ya da bulunamıyor; olay uygulandı.</summary>
    Actor = 2,

    /// <summary>Aggregate bulutta başka bir şubenin sahipliğinde; akış bekletildi.</summary>
    Ownership = 3,

    /// <summary>Belgenin satırları bulutta güvenle eşlenemiyor (satır anahtarı yok); akış bekletildi.</summary>
    MissingLineKey = 4,

    /// <summary>
    /// Kutudan gelen kasa kapanışının toplamları bulutun kendi ödeme ve kasa hareketi toplamlarından
    /// farklı; olay uygulandı, kutunun değeri kaldı.
    /// </summary>
    CashDifference = 5,

    /// <summary>
    /// Gönderilmiş transfer hedef kutuda iptal edildi ve kaynak şubenin kutusu var. Kaynak stoğunu geri
    /// yüklemek kaynak kutunun işidir; bulut stoğa dokunmadı, olay uygulandı.
    /// </summary>
    TransferRestorePending = 6
}
