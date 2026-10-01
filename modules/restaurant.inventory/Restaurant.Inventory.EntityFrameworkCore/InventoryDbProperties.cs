namespace Restaurant.Inventory;

public static class InventoryDbProperties
{
    public static string DbTablePrefix { get; set; } = "Inventory_";

    public static string? DbSchema { get; set; } = null;

    public const string ConnectionStringName = "Default";
}