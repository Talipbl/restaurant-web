using System;
using Microsoft.EntityFrameworkCore;
using Volo.Abp;

namespace Restaurant.Inventory.Entities
{
    /// <summary>
    /// SupplierReturn's owned koleksiyonu. Bir iade belgesi oluşturulduktan sonra satırları DEĞİŞTİRİLEMEZ.
    /// </summary>
    [Owned]
    public class SupplierReturnLine
    {
        public int Id { get; private set; }

        /// <summary>
        /// Satırın her veritabanında aynı kalan kimliği. <see cref="Id"/> her veritabanında ayrı
        /// üretilir; kutuda yazılan satır bulutta bu anahtarla bulunur. Satır oluşturulurken bir kez
        /// üretilir ve değişmez.
        /// </summary>
        public Guid LineKey { get; private set; }

        /// <summary>Bağlı olduğu GoodsReceiptLine.Id - miktar sınırı ve kabul fiyatı buradan gelir.</summary>
        public int GoodsReceiptLineId { get; private set; }

        /// <summary>
        /// Bağlı mal kabul satırının her veritabanında aynı kalan anahtarı. <see cref="GoodsReceiptLineId"/>
        /// yerel kimliktir; kutuda yazılan iade bulutta mal kabul satırını bu anahtarla bulur.
        /// </summary>
        public Guid? GoodsReceiptLineKey { get; private set; }

        public Guid IngredientDefinitionId { get; private set; }

        /// <summary>İade edilen miktar, PurchaseUnitCode cinsinden (bkz. GoodsReceiptLine.Quantity ile aynı birim).</summary>
        public decimal Quantity { get; private set; }

        public string PurchaseUnitCode { get; private set; }

        /// <summary>
        /// GoodsReceiptLine.UnitPrice'tan CREATE ANINDA kopyalanır: malın KABUL EDİLDİĞİ fiyat üzerinden değerlenir.
        /// </summary>
        public decimal UnitCostAtReceipt { get; private set; }

        public SupplierReturnReasonType ReasonType { get; private set; }

        /// <summary>Yalnızca ReasonType=Other iken dolu (zorunlu).</summary>
        public string? ReasonNote { get; private set; }

        /// <summary>Quantity * UnitCostAtReceipt, 2 ondalığa yuvarlanmış.</summary>
        public decimal LineAmount { get; private set; }

        private SupplierReturnLine() { }

        internal SupplierReturnLine(
            int goodsReceiptLineId,
            Guid goodsReceiptLineKey,
            Guid ingredientDefinitionId,
            decimal quantity,
            string purchaseUnitCode,
            decimal unitCostAtReceipt,
            SupplierReturnReasonType reasonType,
            string? reasonNote)
        {
            LineKey = Guid.NewGuid();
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
            GoodsReceiptLineKey = goodsReceiptLineKey;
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
