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

        /// <summary>Satır oluşturulurken donan KDV oranı 0-100 aralığı dışında olamaz.</summary>
        public const string TaxRateOutOfRange = "Order:TaxRateOutOfRange";

        /* ========================================
         * ORDER STATUS / LIFECYCLE
         * ======================================== */
        public const string OrderClosedOrCancelled = "Order:OrderClosedOrCancelled";
        public const string OrderFulfillmentNotComplete = "Order:OrderFulfillmentNotComplete";

        /* ========================================
         * WRITE OWNERSHIP
         * ======================================== */
        /// <summary>Şube otoritesinde sipariş, terminal bağlamı olmadan açılamaz.</summary>
        public const string OrderTerminalRequired = "Order:TerminalRequired";

        public const string OrderWriteAuthorityMismatch = "Order:WriteAuthorityMismatch";
        public const string OrderOwnershipVersionMismatch = "Order:OwnershipVersionMismatch";
        public const string OrderOwnershipTransferNotAllowed = "Order:OwnershipTransferNotAllowed";
        public const string OrderOwnershipNoOp = "Order:OwnershipNoOp";
        public const string OrderOwnershipReleaseRequiresClosedOrder = "Order:OwnershipReleaseRequiresClosedOrder";

        /* ========================================
         * ORDER LINE STATUS / LIFECYCLE
         * ======================================== */
        public const string InvalidLineStatusTransition = "Order:InvalidLineStatusTransition";
        public const string OnlyNewLineCanBeModified = "Order:OnlyNewLineCanBeModified";
        public const string LineNotFiredYet = "Order:LineNotFiredYet";
        public const string NoLinesSelected = "Order:NoLinesSelected";
        public const string WasteReasonRequired = "Order:WasteReasonRequired";
        public const string WasteReasonNoteRequired = "Order:WasteReasonNoteRequired";
        public const string InvalidWasteReason = "Order:InvalidWasteReason";

        /// <summary>Yalnızca StockMode≠Recipe olan ürünler mutfağı atlayıp doğrudan Teslim'e geçebilir.</summary>
        public const string ProductRequiresKitchenPreparation = "Order:ProductRequiresKitchenPreparation";

        /* ========================================
         * ORDER APPLICATION SERVICE
         * ======================================== */
        public const string ProductNotAvailableForSale = "Order:ProductNotAvailableForSale";

        /// <summary>Merkezde pasifleştirilmiş/kaldırılmış ürün yeni satışa eklenemez.</summary>
        public const string ProductIsNotActive = "Order:ProductIsNotActive";

        /// <summary>Katalog sürümü damgası yalnızca bir kez yazılır.</summary>
        public const string CatalogVersionAlreadyStamped = "Order:CatalogVersionAlreadyStamped";

        /* ========================================
         * PAYMENT
         * ======================================== */
        public const string PaymentAmountMustBePositive = "Order:PaymentAmountMustBePositive";
        public const string TipCannotBeNegative = "Order:TipCannotBeNegative";
        public const string PaymentExceedsOrderTotal = "Order:PaymentExceedsOrderTotal";
        public const string OrderNotFullyPaid = "Order:OrderNotFullyPaid";

        /* ========================================
         * DISCOUNT - sipariş toplamına uygulanan indirimin satırlara pro-rata dağıtımı
         * ======================================== */
        public const string DiscountAmountCannotBeNegative = "Order:DiscountAmountCannotBeNegative";
        public const string DiscountExceedsLineAmount = "Order:DiscountExceedsLineAmount";
        public const string DiscountExceedsOrderTotal = "Order:DiscountExceedsOrderTotal";
        public const string DiscountCannotBeChangedAfterPayment = "Order:DiscountCannotBeChangedAfterPayment";

        /* ========================================
         * TABLE / SERVICE TYPE
         * ======================================== */
        public const string TableAlreadyOccupied = "Order:TableAlreadyOccupied";
        public const string TableRequiredForDineIn = "Order:TableRequiredForDineIn";
        public const string TableNotAllowedForServiceType = "Order:TableNotAllowedForServiceType";
        public const string DuplicateTableNumber = "Order:DuplicateTableNumber";
        public const string OccupiedTableCannotBeDeleted = "Order:OccupiedTableCannotBeDeleted";

        /* ========================================
         * MODIFIER GROUPS
         * ======================================== */
        public const string ModifierOptionNotApplicableToProduct = "Order:ModifierOptionNotApplicableToProduct";
        public const string ModifierOptionInactive = "Order:ModifierOptionInactive";
        public const string RequiredModifierGroupNotSelected = "Order:RequiredModifierGroupNotSelected";
        public const string MultipleOptionsSelectedForSingleSelectGroup = "Order:MultipleOptionsSelectedForSingleSelectGroup";
        public const string DuplicateModifierOptionSelected = "Order:DuplicateModifierOptionSelected";

        /* ========================================
         * MENU
         * ======================================== */
        public const string ProductNotAvailableOnActiveMenu = "Order:ProductNotAvailableOnActiveMenu";

        /* ========================================
         * REPLAY (kutuda yapılmış satışın bulutta uygulanması)
         * ======================================== */
        public const string ReplaySourceLineMismatch = "Order:ReplaySourceLineMismatch";
        public const string ReplayCatalogItemNotFound = "Order:ReplayCatalogItemNotFound";
    }
}
