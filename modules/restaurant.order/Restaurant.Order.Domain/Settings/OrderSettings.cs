namespace Restaurant.Order
{
    public static class OrderSettings
    {
        public const string GroupName = "Order";

        /// <summary>bkz. REST-221 - açık adisyon listesinde "uzun süre açık" vurgusu için eşik (dakika).</summary>
        public const string LongOpenOrderThresholdMinutes = GroupName + ".LongOpenOrderThresholdMinutes";
    }
}
