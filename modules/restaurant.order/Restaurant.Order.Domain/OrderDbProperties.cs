namespace Restaurant.Order.Domain
{
    public static class OrderDbProperties
    {
        public static string DbTablePrefix { get; set; } = "Order_";

        public static string? DbSchema { get; set; } = null;

        public const string ConnectionStringName = "Default";
    }
}
