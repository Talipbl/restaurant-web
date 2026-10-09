namespace Restaurant.Sync.Events;

/// <summary>Bulutun bir olay için ürettiği okuma sonucu.</summary>
public enum SyncEventReadOutcome
{
    /// <summary>Gövde bugünkü modelde eksiksiz; tablolara yansıtılabilir.</summary>
    Applicable = 0,

    /// <summary>
    /// Gövdede boş olamayan bir alan yok ve varsayılanı tanımlı değil. Olay uygulanmaz, akışta bekler;
    /// alan tanımlandığında ya da kutu güncellendiğinde yeniden denenir.
    /// </summary>
    Hold = 1,

    /// <summary>Bulut olayı şimdi okuyamıyor ama güncellenince okuyabilir; yeniden denenir.</summary>
    TransientReject = 2,

    /// <summary>Olay hiçbir zaman okunamaz (bozuk zarf ya da gövde); yeniden denemek sonucu değiştirmez.</summary>
    PermanentReject = 3
}
