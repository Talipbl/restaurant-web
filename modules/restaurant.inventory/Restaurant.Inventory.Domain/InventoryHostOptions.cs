namespace Restaurant.Inventory;

/// <summary>
/// Envanter işleminin hangi host'ta çalıştığı. Şube kutusu yalnız kendi şubesinin stoğunu yazar;
/// başka bir şubenin stoğuna dokunan sonucu o şubenin yazarı uygular.
/// </summary>
public class InventoryHostOptions
{
    /// <summary>İşlem şube kutusunda mı çalışıyor; kutu modülü açar, bulutta kapalıdır.</summary>
    public bool IsBranchBox { get; set; }
}
