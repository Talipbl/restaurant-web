namespace Restaurant.Sync.Events;

/// <summary>Bulutun aldığı bir olayın durumu.</summary>
public enum SyncEventInboxStatus
{
    /// <summary>Olay alındı ama uygulanmadı; akış bekliyor. Neden kayıttaki hata kodundadır.</summary>
    Waiting = 0,

    /// <summary>Olay bulut tablolarına yansıtıldı.</summary>
    Applied = 1
}
