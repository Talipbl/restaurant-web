using System;
using Microsoft.EntityFrameworkCore;
using Volo.Abp;

namespace Restaurant.Inventory.Entities
{
    /// <summary>
    /// GoodsReceipt'in owned satırları. Belge oluşturulduktan sonra değiştirilemez.
    /// </summary>
    [Owned]
    public class GoodsReceiptLine
    {
        public int Id { get; private set; }

        /// <summary>
        /// Satırın her veritabanında aynı kalan kimliği. <see cref="Id"/> her veritabanında ayrı
        /// üretilir; kutuda yazılan satır bulutta bu anahtarla bulunur. Satır oluşturulurken bir kez
        /// üretilir ve değişmez.
        /// </summary>
        public Guid LineKey { get; private set; }

        /// <summary>Bağlı olduğu PurchaseOrderLine.Id.</summary>
        public int PurchaseOrderLineId { get; private set; }

        public Guid IngredientDefinitionId { get; private set; }

        /// <summary>Kabul edilen miktar, PurchaseUnitCode cinsinden (satın alma birimi).</summary>
        public decimal Quantity { get; private set; }

        public string PurchaseUnitCode { get; private set; }

        /// <summary>Fatura veya irsaliyedeki birim fiyat, KDV hariç.</summary>
        public decimal UnitPrice { get; private set; }

        public decimal TaxRate { get; private set; }

        /// <summary>Quantity * UnitPrice, 2 ondalığa yuvarlanmış.</summary>
        public decimal LineNetAmount { get; private set; }

        public decimal LineTaxAmount { get; private set; }

        /// <summary>
        /// Bu kabul, sipariş satırının kalan miktarını aşıyor mu. Reddetme değil, yalnızca işaretleme.
        /// </summary>
        public bool IsOverReceipt { get; private set; }

        /// <summary>
        /// Sipariş birim fiyatına göre sapma oranı. Sipariş fiyatı 0 ise null döner.
        /// </summary>
        public decimal? PriceDeviationPercent { get; private set; }

        /// <summary>Opsiyonel parti numarası. Doluysa stok ilgili partiye yazılır.</summary>
        public string? BatchNumber { get; private set; }

        /// <summary>bkz. BatchNumber. Doluyken BatchNumber da dolu olmalıdır.</summary>
        public DateTime? ExpirationDate { get; private set; }

        private GoodsReceiptLine() { }

        internal GoodsReceiptLine(
            int purchaseOrderLineId,
            Guid ingredientDefinitionId,
            decimal quantity,
            string purchaseUnitCode,
            decimal unitPrice,
            decimal taxRate,
            bool isOverReceipt,
            decimal orderedUnitPrice,
            string? batchNumber = null,
            DateTime? expirationDate = null)
        {
            LineKey = Guid.NewGuid();
            if (quantity <= 0)
            {
                throw new BusinessException(InventoryErrorCodes.GoodsReceiptQuantityMustBePositive)
                    .WithData("Quantity", quantity);
            }

            if (unitPrice < 0)
            {
                throw new BusinessException(InventoryErrorCodes.GoodsReceiptUnitPriceCannotBeNegative)
                    .WithData("UnitPrice", unitPrice);
            }

            if (expirationDate.HasValue && string.IsNullOrWhiteSpace(batchNumber))
            {
                throw new BusinessException(InventoryErrorCodes.BatchNumberRequiredWhenExpirationDateSet);
            }

            PurchaseOrderLineId = purchaseOrderLineId;
            IngredientDefinitionId = ingredientDefinitionId;
            Quantity = quantity;
            PurchaseUnitCode = Check.NotNullOrWhiteSpace(
                purchaseUnitCode, nameof(purchaseUnitCode), SupplierIngredientConsts.MaxPurchaseUnitCodeLength);
            UnitPrice = unitPrice;
            TaxRate = taxRate;
            IsOverReceipt = isOverReceipt;

            PriceDeviationPercent = orderedUnitPrice == 0
                ? null
                : Math.Round((unitPrice - orderedUnitPrice) / orderedUnitPrice * 100m, 2, MidpointRounding.AwayFromZero);

            LineNetAmount = Math.Round(Quantity * UnitPrice, 2, MidpointRounding.AwayFromZero);
            LineTaxAmount = Math.Round(LineNetAmount * TaxRate / 100m, 2, MidpointRounding.AwayFromZero);

            BatchNumber = batchNumber;
            ExpirationDate = expirationDate?.Date;
        }
    }
}
