namespace Restaurant.Order
{
    public static class OrderErrorCodes
    {
        /* ========================================
         * ORDER / ORDER LINE
         * ======================================== */
        public const string QuantityMustBePositive = "Order:QuantityMustBePositive";
        public const string UnitPriceCannotBeNegative = "Order:UnitPriceCannotBeNegative";
        public const string OrderLineNotFound = "Order:OrderLineNotFound";

        /* ========================================
         * ORDER NUMBER GENERATION
         * ======================================== */
        public const string OrderNumberConcurrencyConflict = "Order:OrderNumberConcurrencyConflict";
    }
}
