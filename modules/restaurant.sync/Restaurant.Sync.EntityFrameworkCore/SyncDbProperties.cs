namespace Restaurant.Sync;

public static class SyncDbProperties
{
    public static string DbTablePrefix { get; set; } = "Sync_";

    public static string? DbSchema { get; set; } = null;

    public const string ConnectionStringName = "Default";
}
