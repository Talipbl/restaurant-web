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

        /* ========================================
         * ORDER STATUS / LIFECYCLE (REST-98)
         * ======================================== */
        public const string InvalidStatusTransition = "Order:InvalidStatusTransition";
        public const string OrderClosedOrCancelled = "Order:OrderClosedOrCancelled";

        /* ========================================
         * ORDER APPLICATION SERVICE (REST-100)
         * ======================================== */
        public const string ProductNotAvailableForSale = "Order:ProductNotAvailableForSale";

        /* ========================================
         * PAYMENT (REST-101)
         * ======================================== */
        public const string PaymentAmountMustBePositive = "Order:PaymentAmountMustBePositive";
        public const string PaymentExceedsOrderTotal = "Order:PaymentExceedsOrderTotal";
        public const string OrderNotFullyPaid = "Order:OrderNotFullyPaid";

        /* ========================================
         * TABLE / SERVICE TYPE (REST-102)
         * ======================================== */
        public const string TableAlreadyOccupied = "Order:TableAlreadyOccupied";
        public const string TableRequiredForDineIn = "Order:TableRequiredForDineIn";
        public const string TableNotAllowedForServiceType = "Order:TableNotAllowedForServiceType";
        public const string DuplicateTableNumber = "Order:DuplicateTableNumber";
        public const string OccupiedTableCannotBeDeleted = "Order:OccupiedTableCannotBeDeleted";
    }
}
