using System;
using Microsoft.EntityFrameworkCore;
using Volo.Abp;

namespace Restaurant.Inventory.Entities
{
    /// <summary>
    /// SupplierReturn'ün owned koleksiyonu (bkz. GoodsReceiptLine - aynı desen). Bir iade belgesi
    /// oluşturulduktan sonra satırları DEĞİŞTİRİLEMEZ.
    /// </summary>
    [Owned]
    public class SupplierReturnLine
    {
        public int Id { get; private set; }

        /// <summary>Bağlı olduğu GoodsReceiptLine.Id - miktar sınırı ve kabul fiyatı buradan gelir (bkz. REST-196).</summary>
        public int GoodsReceiptLineId { get; private set; }

        public Guid IngredientDefinitionId { get; private set; }

        /// <summary>İade edilen miktar, PurchaseUnitCode cinsinden (bkz. GoodsReceiptLine.Quantity ile aynı birim).</summary>
        public decimal Quantity { get; private set; }

        public string PurchaseUnitCode { get; private set; }

        /// <summary>
        /// bkz. REST-196 - GoodsReceiptLine.UnitPrice'tan CREATE ANINDA kopyalanır: iade, İADE
        /// ANINDAKİ güncel ağırlıklı ortalama DEĞİL, malın KABUL EDİLDİĞİ fiyat üzerinden değerlenir.
        /// </summary>
        public decimal UnitCostAtReceipt { get; private set; }

        public SupplierReturnReasonType ReasonType { get; private set; }

        /// <summary>Yalnızca ReasonType=Other iken dolu (zorunlu).</summary>
        public string? ReasonNote { get; private set; }

        /// <summary>Quantity * UnitCostAtReceipt, 2 ondalığa yuvarlanmış (bkz. GoodsReceiptLine.LineNetAmount - aynı desen).</summary>
        public decimal LineAmount { get; private set; }

        private SupplierReturnLine() { }

        internal SupplierReturnLine(
            int goodsReceiptLineId,
            Guid ingredientDefinitionId,
            decimal quantity,
            string purchaseUnitCode,
            decimal unitCostAtReceipt,
            SupplierReturnReasonType reasonType,
            string? reasonNote)
        {
            if (quantity <= 0)
            {
                throw new BusinessException(InventoryErrorCodes.SupplierReturnQuantityMustBePositive)
                    .WithData("Quantity", quantity);
            }

            if (!Enum.IsDefined(typeof(SupplierReturnReasonType), reasonType))
            {
                throw new BusinessException(InventoryErrorCodes.InvalidSupplierReturnReasonType)
                    .WithData("ReasonType", reasonType);
            }

            if (reasonType == SupplierReturnReasonType.Other && string.IsNullOrWhiteSpace(reasonNote))
            {
                throw new BusinessException(InventoryErrorCodes.SupplierReturnReasonNoteRequired);
            }

            GoodsReceiptLineId = goodsReceiptLineId;
            IngredientDefinitionId = ingredientDefinitionId;
            Quantity = quantity;
            PurchaseUnitCode = Check.NotNullOrWhiteSpace(
                purchaseUnitCode, nameof(purchaseUnitCode), SupplierIngredientConsts.MaxPurchaseUnitCodeLength);
            UnitCostAtReceipt = unitCostAtReceipt;
            ReasonType = reasonType;
            ReasonNote = reasonType == SupplierReturnReasonType.Other ? reasonNote : null;

            LineAmount = Math.Round(Quantity * UnitCostAtReceipt, 2, MidpointRounding.AwayFromZero);
        }
    }
}
