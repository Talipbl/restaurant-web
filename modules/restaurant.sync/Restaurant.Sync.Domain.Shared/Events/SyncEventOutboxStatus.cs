namespace Restaurant.Sync.Events;

/// <summary>Kutuda yazılmış bir olayın gönderim durumu.</summary>
public enum SyncEventOutboxStatus
{
    /// <summary>Gönderilmeyi bekliyor; geçici ret aldıysa sonraki deneme zamanını bekler.</summary>
    Pending = 0,

    /// <summary>Bulut olayı kabul etti.</summary>
    Sent = 1,

    /// <summary>
    /// Bulut olayı kalıcı olarak reddetti. Akış burada durur ve kendiliğinden yeniden denenmez: kalıcı
    /// retlerin nedeni (zarf, kutu kimliği, bütünlük) aynı olay yeniden gönderilince değişmez.
    /// </summary>
    Rejected = 2
}
