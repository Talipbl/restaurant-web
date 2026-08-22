namespace Restaurant.Inventory;

public static class InventoryErrorCodes
{
    /* ========================================
     * INGREDIENT
     * ======================================== */
    public const string InvalidWasteRate = "Inventory:InvalidWasteRate";

    /* ========================================
     * UNIT CONVERSION
     * ======================================== */
    public const string ConversionUnitSameAsBaseUnit = "Inventory:ConversionUnitSameAsBaseUnit";
    public const string UnitConversionAlreadyExists = "Inventory:UnitConversionAlreadyExists";
    public const string ConversionFactorRequired = "Inventory:ConversionFactorRequired";
    public const string UnitConversionNotFound = "Inventory:UnitConversionNotFound";

    /* ========================================
     * INVENTORY MANAGER
     * ======================================== */
    public const string InsufficientStock = "Inventory:InsufficientStock";
    public const string BulkInsufficientStock = "Inventory:BulkInsufficientStock";
    public const string IngredientDefinitionNotFound = "Inventory:IngredientDefinitionNotFound";
    public const string StockConcurrencyConflict = "Inventory:StockConcurrencyConflict";
    public const string IngredientUsedInActiveRecipe = "Inventory:IngredientUsedInActiveRecipe";

    /* ========================================
     * ORDER COMPLETED EVENT HANDLER (REST-104/136)
     * ======================================== */
    public const string ProductHasNoActiveRecipeForSale = "Inventory:ProductHasNoActiveRecipeForSale";

    /* ========================================
     * INGREDIENT APP SERVICE
     * ======================================== */
    public const string DuplicateIngredientCode = "Inventory:DuplicateIngredientCode";
    public const string OrganizationUnitNotFound = "Inventory:OrganizationUnitNotFound";
    public const string InvalidUnit = "Inventory:InvalidUnit";

    /* ========================================
     * SUPPLIER APP SERVICE
     * ======================================== */
    public const string DuplicateSupplierCode = "Inventory:DuplicateSupplierCode";
    public const string DuplicateSupplierVknTckn = "Inventory:DuplicateSupplierVknTckn";

    /* ========================================
     * STOCK TRANSACTION APP SERVICE
     * ======================================== */
    public const string InvalidTransactionType = "Inventory:InvalidTransactionType";
    public const string QuantityCannotBeZero = "Inventory:QuantityCannotBeZero";
    public const string QuantityMustBePositive = "Inventory:QuantityMustBePositive";

    /* ========================================
     * SUPPLIER INGREDIENT APP SERVICE (REST-142)
     * ======================================== */
    public const string InvalidPurchaseUnitForIngredient = "Inventory:InvalidPurchaseUnitForIngredient";
    public const string OverlappingSupplierIngredientPriceRange = "Inventory:OverlappingSupplierIngredientPriceRange";
    public const string MultipleCurrentSupplierIngredientPricesFound = "Inventory:MultipleCurrentSupplierIngredientPricesFound";
    public const string SupplierIngredientCurrencyMismatch = "Inventory:SupplierIngredientCurrencyMismatch";
    public const string SupplierIngredientValidToBeforeValidFrom = "Inventory:SupplierIngredientValidToBeforeValidFrom";

    /* ========================================
     * PURCHASE ORDER (REST-143)
     * ======================================== */
    public const string InvalidPurchaseOrderStatusTransition = "Inventory:InvalidPurchaseOrderStatusTransition";
    public const string PurchaseOrderLineNotFound = "Inventory:PurchaseOrderLineNotFound";
    public const string PurchaseOrderNotEditableInCurrentStatus = "Inventory:PurchaseOrderNotEditableInCurrentStatus";
    public const string PurchaseOrderMustHaveAtLeastOneLine = "Inventory:PurchaseOrderMustHaveAtLeastOneLine";
    public const string DuplicatePurchaseOrderNumber = "Inventory:DuplicatePurchaseOrderNumber";
    public const string PurchaseOrderQuantityMustBePositive = "Inventory:PurchaseOrderQuantityMustBePositive";
    public const string PurchaseOrderUnitPriceCannotBeNegative = "Inventory:PurchaseOrderUnitPriceCannotBeNegative";
    public const string PurchaseOrderTaxRateInvalid = "Inventory:PurchaseOrderTaxRateInvalid";
    public const string PurchaseOrderNotInReceivableStatus = "Inventory:PurchaseOrderNotInReceivableStatus";
    public const string PurchaseOrderHasReceivedGoods = "Inventory:PurchaseOrderHasReceivedGoods";

    /* ========================================
     * GOODS RECEIPT (REST-144/157/158)
     * ======================================== */
    public const string GoodsReceiptQuantityMustBePositive = "Inventory:GoodsReceiptQuantityMustBePositive";
    public const string GoodsReceiptUnitPriceCannotBeNegative = "Inventory:GoodsReceiptUnitPriceCannotBeNegative";
    public const string GoodsReceiptMustHaveAtLeastOneLine = "Inventory:GoodsReceiptMustHaveAtLeastOneLine";
    public const string GoodsReceiptLineNotFoundOnPurchaseOrder = "Inventory:GoodsReceiptLineNotFoundOnPurchaseOrder";
    public const string DuplicateGoodsReceiptLineForPurchaseOrderLine = "Inventory:DuplicateGoodsReceiptLineForPurchaseOrderLine";

    /* ========================================
     * ORDER SUGGESTIONS (REST-145/161/162/163)
     * ======================================== */
    public const string OrderSuggestionConversionMustHaveAtLeastOneLine = "Inventory:OrderSuggestionConversionMustHaveAtLeastOneLine";

    /* ========================================
     * STOCK COUNT (REST-146/164/165/166/167)
     * ======================================== */
    public const string InvalidStockCountStatusTransition = "Inventory:InvalidStockCountStatusTransition";
    public const string StockCountLineNotFound = "Inventory:StockCountLineNotFound";
    public const string StockCountNotEditableInCurrentStatus = "Inventory:StockCountNotEditableInCurrentStatus";
    public const string StockCountMustHaveAtLeastOneLine = "Inventory:StockCountMustHaveAtLeastOneLine";
    public const string DuplicateIngredientInStockCount = "Inventory:DuplicateIngredientInStockCount";
    public const string StockCountActualQuantityCannotBeNegative = "Inventory:StockCountActualQuantityCannotBeNegative";
    public const string StockCountSessionAlreadyOpen = "Inventory:StockCountSessionAlreadyOpen";
    public const string StockCountBranchHasOpenOrders = "Inventory:StockCountBranchHasOpenOrders";

    /* ========================================
     * STOCK TRANSFER (REST-147/170/171/172/173)
     * ======================================== */
    public const string StockTransferSourceEqualsDestination = "Inventory:StockTransferSourceEqualsDestination";
    public const string StockTransferNotEditableInCurrentStatus = "Inventory:StockTransferNotEditableInCurrentStatus";
    public const string StockTransferMustHaveAtLeastOneLine = "Inventory:StockTransferMustHaveAtLeastOneLine";
    public const string StockTransferQuantityMustBePositive = "Inventory:StockTransferQuantityMustBePositive";
    public const string DuplicateIngredientDefinitionInStockTransfer = "Inventory:DuplicateIngredientDefinitionInStockTransfer";
    public const string InvalidStockTransferStatusTransition = "Inventory:InvalidStockTransferStatusTransition";
    public const string StockTransferReceivedQuantityCannotBeNegative = "Inventory:StockTransferReceivedQuantityCannotBeNegative";
    public const string StockTransferReceivedQuantityExceedsSent = "Inventory:StockTransferReceivedQuantityExceedsSent";
    public const string StockTransferReceivedQuantityRequiredForAllLines = "Inventory:StockTransferReceivedQuantityRequiredForAllLines";
    public const string StockTransferOnlySourceBranchCanSend = "Inventory:StockTransferOnlySourceBranchCanSend";
    public const string StockTransferOnlyDestinationBranchCanReceive = "Inventory:StockTransferOnlyDestinationBranchCanReceive";
    public const string StockTransferOnlyDestinationBranchCanCancel = "Inventory:StockTransferOnlyDestinationBranchCanCancel";

    /* ========================================
     * PRODUCTION ORDER (REST-175)
     * ======================================== */
    public const string ProductionTargetQuantityMustBePositive = "Inventory:ProductionTargetQuantityMustBePositive";
    public const string ProductionActualQuantityMustBePositive = "Inventory:ProductionActualQuantityMustBePositive";
    public const string ProductionQuantityMustBePositive = "Inventory:ProductionQuantityMustBePositive";
    public const string RecipeNotStockTracked = "Inventory:RecipeNotStockTracked";

    /* ========================================
     * STOCK BATCH / EXPIRATION TRACKING (REST-176)
     * ======================================== */
    public const string BatchNumberRequiredWhenExpirationDateSet = "Inventory:BatchNumberRequiredWhenExpirationDateSet";

    /* ========================================
     * SUPPLIER RETURN (REST-196)
     * ======================================== */
    public const string SupplierReturnQuantityMustBePositive = "Inventory:SupplierReturnQuantityMustBePositive";
    public const string SupplierReturnMustHaveAtLeastOneLine = "Inventory:SupplierReturnMustHaveAtLeastOneLine";
    public const string DuplicateSupplierReturnLineForGoodsReceiptLine = "Inventory:DuplicateSupplierReturnLineForGoodsReceiptLine";
    public const string SupplierReturnLineNotFoundOnGoodsReceipt = "Inventory:SupplierReturnLineNotFoundOnGoodsReceipt";
    public const string SupplierReturnQuantityExceedsReceived = "Inventory:SupplierReturnQuantityExceedsReceived";
    public const string SupplierReturnReasonNoteRequired = "Inventory:SupplierReturnReasonNoteRequired";
    public const string InvalidSupplierReturnReasonType = "Inventory:InvalidSupplierReturnReasonType";
}
