namespace Restaurant.Sync;

/// <summary>Şube kutusundaki komut outbox kaydının teslim durumu.</summary>
public enum SyncCommandStatus
{
    Pending = 0,
    Sending = 1,
    Failed = 2,
    Sent = 3,
    DeadLettered = 4
}
