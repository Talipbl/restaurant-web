using System;
using System.Collections.Generic;
using System.Text;

namespace Restaurant.Inventory
{
    public static class IngredientConsts
    {
        public const int MaxNameLength = 200;
        public const int MaxCodeLength = 50;

        public const int MaxDescriptionLength = 1000;
    }

    public static class StockTransactionConsts
    {
        public const int MaxReferenceNumberLength = 100;
        public const int MaxNotesLength = 500;
    }

    public static class SupplierConsts
    {
        public const int MaxTitleLength = 256;

        public const int MaxCodeLength = 64;

        // 10 = VKN
        // 11 = TCKN
        public const int IdentityNumberLength = 11;

        public const int MaxDescriptionLength = 1000;

        public const int MaxTaxOfficeLength = 100;

        public const int MaxContactPersonLength = 150;

        public const int MaxPhoneNumberLength = 30;

        public const int MaxEmailLength = 256;

        public const int MaxAddressLength = 500;
    }

    public static class SupplierIngredientConsts
    {
        public const int MaxCurrencyLength = 3;

        public const int MaxPurchaseUnitCodeLength = 10;
    }

    public static class PurchaseOrderConsts
    {
        public const int MaxOrderNumberLength = 50;

        public const int MaxNotesLength = 1000;

        public const int MaxCurrencyLength = 3;
    }

    public static class GoodsReceiptConsts
    {
        public const int MaxDocumentNumberLength = 50;

        public const int MaxNotesLength = 1000;
    }

    public static class SupplierReturnConsts
    {
        public const int MaxDocumentNumberLength = 50;

        public const int MaxNotesLength = 1000;

        public const int MaxReasonNoteLength = 500;
    }

    public static class StockCountConsts
    {
        public const int MaxCountNumberLength = 50;

        public const int MaxNotesLength = 1000;
    }

    public static class StockTransferConsts
    {
        public const int MaxTransferNumberLength = 50;

        public const int MaxNotesLength = 1000;

        public const int MaxUnitCodeLength = 10;
    }

    public static class ProductionOrderConsts
    {
        public const int MaxProductionNumberLength = 50;

        public const int MaxNotesLength = 1000;

        public const int MaxUnitCodeLength = 10;

        public const int MaxPortionUnitLength = 20;

        public const int MaxCurrencyLength = 3;
    }

    public static class StockBatchConsts
    {
        public const int MaxBatchNumberLength = 100;
    }
}
