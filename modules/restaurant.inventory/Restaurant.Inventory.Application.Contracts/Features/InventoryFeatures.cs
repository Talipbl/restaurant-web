namespace Restaurant.Inventory.Features;

public static class InventoryFeatures
{
    public const string GroupName = "Restaurant.Inventory";

    /// <summary>Procurement, Inventory'nin alt özelliğidir.
    /// Feature zorlaması ayrıca uygulanır.</summary>
    public static class Procurement
    {
        public const string Default = GroupName + ".Procurement";
    }
}
