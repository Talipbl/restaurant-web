using System;
using Microsoft.EntityFrameworkCore;
using Volo.Abp;

namespace Restaurant.Inventory.Entities
{
    /// <summary>
    /// GoodsReceipt'in owned koleksiyonu (bkz. PurchaseOrderLine - aynı desen). Bir mal kabul
    /// belgesi oluşturulduktan sonra satırları DEĞİŞTİRİLEMEZ - StockTransaction gibi, geçmişe
    /// dönük bir kayıt niteliğindedir (düzeltme gerekiyorsa yeni bir stok hareketi/düzeltme
    /// kaydı ile telafi edilir, bu belge güncellenmez).
    /// </summary>
    [Owned]
    public class GoodsReceiptLine
    {
        public int Id { get; private set; }

        /// <summary>Bağlı olduğu PurchaseOrderLine.Id (aynı PurchaseOrder içinde, bkz. REST-158).</summary>
        public int PurchaseOrderLineId { get; private set; }

        public Guid IngredientDefinitionId { get; private set; }

        /// <summary>Kabul edilen miktar, PurchaseUnitCode cinsinden (satın alma birimi).</summary>
        public decimal Quantity { get; private set; }

        public string PurchaseUnitCode { get; private set; }

        /// <summary>Fatura/irsaliyedeki gerçekleşen birim fiyat, KDV HARİÇ (bkz. REST-158).</summary>
        public decimal UnitPrice { get; private set; }

        public decimal TaxRate { get; private set; }

        /// <summary>Quantity * UnitPrice, 2 ondalığa yuvarlanmış (bkz. PurchaseOrderLine - aynı desen).</summary>
        public decimal LineNetAmount { get; private set; }

        public decimal LineTaxAmount { get; private set; }

        /// <summary>
        /// Bu kabul, sipariş satırının kalan miktarını aşıyor mu (bkz. REST-158: "Fazla kabul
        /// edilen miktar stoka giriyor ve işaretleniyor"). Reddetme değil, yalnızca işaretleme.
        /// </summary>
        public bool IsOverReceipt { get; private set; }

        /// <summary>
        /// (UnitPrice - sipariş birim fiyatı) / sipariş birim fiyatı * 100. Sipariş fiyatı 0 ise
        /// null (sapma oranı anlamsız). Belgede kalıcı olarak saklanır (bkz. REST-158: "sapma
        /// belgede saklanır") - eşik aşımı uyarısı ise GoodsReceiptAppService'te O ANKİ ayar
        /// değeriyle karşılaştırılarak üretilir, burada saklanmaz (eşik sonradan değişebilir).
        /// </summary>
        public decimal? PriceDeviationPercent { get; private set; }

        /// <summary>bkz. REST-176 - opsiyonel parti no. Doluyken InventoryManager.AddStockAsync bu miktarı kendi StockBatch'ine yazar.</summary>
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
