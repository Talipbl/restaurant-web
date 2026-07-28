namespace Restaurant.Inventory.Settings;

public static class InventorySettings
{
    public const string GroupName = "Inventory";

    /// <summary>
    /// Stok düşümünün (ConsumeStockAsync) mevcut stoğun altına inmesine izin verilip verilmeyeceği.
    /// </summary>
    public const string AllowNegativeStock = GroupName + ".AllowNegativeStock";

    /// <summary>
    /// Yeni ingredient oluştururken fire oranı belirtilmezse kullanılacak varsayılan fire oranı (%).
    /// </summary>
    public const string DefaultWasteRate = GroupName + ".DefaultWasteRate";
}
