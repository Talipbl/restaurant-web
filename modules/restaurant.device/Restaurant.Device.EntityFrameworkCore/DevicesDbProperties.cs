namespace Restaurant.Devices;

public static class DevicesDbProperties
{
    public static string DbTablePrefix { get; set; } = "Devices_";

    public static string? DbSchema { get; set; } = null;

    public const string ConnectionStringName = "Default";
}
