using Restaurant.Sync.Bootstrap;

namespace Restaurant.Sync.Events;

/// <summary>
/// Kutunun yukarı gönderdiği tek kayıt: zarf ve aggregate'in EF satır biçimindeki durumu.
/// Gövde başlangıç paketinin kullandığı <see cref="BootstrapRow"/> biçimidir.
/// </summary>
public class SyncEvent
{
    public SyncEventEnvelope Envelope { get; set; } = new();

    public BootstrapRow Body { get; set; } = new();
}
