namespace Restaurant.Order
{
    public static class OrderConsts
    {
        public const int MaxOrderNumberLength = 40;

        public const int MaxOwnershipTransferReasonLength = 512;
    }

    public static class TableConsts
    {
        public const int MaxNumberLength = 20;

        /// <summary>bkz. REST-226 - masa/bölge karşılaştırması için opsiyonel gruplama etiketi (ör. "Teras", "Salon", "VIP").</summary>
        public const int MaxZoneLength = 100;
    }

    public static class OrderLineConsts
    {
        public const int MaxWasteReasonNoteLength = 500;
    }
}
