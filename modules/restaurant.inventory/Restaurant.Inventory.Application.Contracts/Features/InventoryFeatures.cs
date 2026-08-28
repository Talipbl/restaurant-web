namespace Restaurant.Inventory.Features;

public static class InventoryFeatures
{
    public const string GroupName = "Restaurant.Inventory";

    /// <summary>bkz. REST-260 kararı - Procurement, Inventory'nin ÇOCUĞU (host ekranında ayrı
    /// satılabilir bir üst düzey ürün değil). İznin/feature'ın fiilen zorlanması (RequiresFeature
    /// ile AppService'lere bağlanması) REST-261 kapsamında.</summary>
    public static class Procurement
    {
        public const string Default = GroupName + ".Procurement";
    }
}
