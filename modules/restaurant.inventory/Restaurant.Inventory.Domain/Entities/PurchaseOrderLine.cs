using System;
using Microsoft.EntityFrameworkCore;
using Volo.Abp;

namespace Restaurant.Inventory.Entities
{
    /// <summary>
    /// PurchaseOrder'ın owned koleksiyonu; kendi başına repository'si yok, yaşam döngüsü
    /// PurchaseOrder'a bağlı (bkz. Restaurant.Order.Entities.OrderLine - aynı desen). Id, DB
    /// tarafından üretilir (OwnsMany + ValueGeneratedOnAdd).
    /// </summary>
    [Owned]
    public class PurchaseOrderLine
    {
        public int Id { get; private set; }

        public Guid IngredientDefinitionId { get; private set; }

        public decimal Quantity { get; private set; }

        public string PurchaseUnitCode { get; private set; }

        /// <summary>Alış birimi başına fiyat, KDV HARİÇ (bkz. REST-152).</summary>
        public decimal UnitPrice { get; private set; }

        public decimal TaxRate { get; private set; }

        /// <summary>
        /// Quantity * UnitPrice, 2 ondalığa yuvarlanmış. Belge toplamı, önce toplayıp sonra
        /// yuvarlamak yerine SATIR bazında yuvarlanmış bu değerlerin toplamıdır - fatura
        /// mutabakatı için (bkz. REST-152).
        /// </summary>
        public decimal LineNetAmount { get; private set; }

        /// <summary>LineNetAmount * TaxRate / 100, 2 ondalığa yuvarlanmış.</summary>
        public decimal LineTaxAmount { get; private set; }

        /// <summary>
        /// Bu satır için bugüne kadar mal kabul edilen toplam miktar (bkz. REST-158). Satın alma
        /// birimi cinsindendir (PurchaseUnitCode ile aynı birim) - stok tarafı ayrıca base unit'e
        /// çevrilir (bkz. GoodsReceiptAppService).
        /// </summary>
        public decimal ReceivedQuantity { get; private set; }

        /// <summary>
        /// Quantity - ReceivedQuantity. Sıfır veya altına indiğinde satır tamamen kabul edilmiş
        /// sayılır; negatif olması aşırı kabul (over-receipt) yapıldığı anlamına gelir.
        /// </summary>
        public decimal RemainingQuantity => Quantity - ReceivedQuantity;

        private PurchaseOrderLine() { }

        internal PurchaseOrderLine(
            Guid ingredientDefinitionId,
            decimal quantity,
            string purchaseUnitCode,
            decimal unitPrice,
            decimal taxRate)
        {
            IngredientDefinitionId = ingredientDefinitionId;
            SetQuantityCore(quantity);
            SetPurchaseUnitCodeCore(purchaseUnitCode);
            SetUnitPriceCore(unitPrice);
            SetTaxRateCore(taxRate);
            Recalculate();
        }

        internal void SetQuantity(decimal quantity)
        {
            SetQuantityCore(quantity);
            Recalculate();
        }

        internal void SetPurchaseUnitCode(string purchaseUnitCode)
        {
            SetPurchaseUnitCodeCore(purchaseUnitCode);
        }

        internal void SetUnitPrice(decimal unitPrice)
        {
            SetUnitPriceCore(unitPrice);
            Recalculate();
        }

        internal void SetTaxRate(decimal taxRate)
        {
            SetTaxRateCore(taxRate);
            Recalculate();
        }

        /// <summary>
        /// Mal kabulde bu satıra kaydedilen miktarı ekler (bkz. REST-158). ReceivedQuantity
        /// sipariş miktarını aşabilir (RemainingQuantity negatif olur) - fazla kabul reddedilmez,
        /// uyarıyla izin verilir (bkz. PurchaseOrder.RegisterGoodsReceiptLine).
        /// </summary>
        internal void RegisterReceivedQuantity(decimal receivedQuantity)
        {
            ReceivedQuantity += receivedQuantity;
        }

        private void SetQuantityCore(decimal quantity)
        {
            if (quantity <= 0)
            {
                throw new BusinessException(InventoryErrorCodes.PurchaseOrderQuantityMustBePositive)
                    .WithData("Quantity", quantity);
            }

            Quantity = quantity;
        }

        private void SetPurchaseUnitCodeCore(string purchaseUnitCode)
        {
            PurchaseUnitCode = Check.NotNullOrWhiteSpace(
                purchaseUnitCode,
                nameof(purchaseUnitCode),
                SupplierIngredientConsts.MaxPurchaseUnitCodeLength
            );
        }

        private void SetUnitPriceCore(decimal unitPrice)
        {
            if (unitPrice < 0)
            {
                throw new BusinessException(InventoryErrorCodes.PurchaseOrderUnitPriceCannotBeNegative)
                    .WithData("UnitPrice", unitPrice);
            }

            UnitPrice = unitPrice;
        }

        private void SetTaxRateCore(decimal taxRate)
        {
            if (taxRate < 0 || taxRate > 100)
            {
                throw new BusinessException(InventoryErrorCodes.PurchaseOrderTaxRateInvalid)
                    .WithData("TaxRate", taxRate);
            }

            TaxRate = taxRate;
        }

        private void Recalculate()
        {
            LineNetAmount = Math.Round(Quantity * UnitPrice, 2, MidpointRounding.AwayFromZero);
            LineTaxAmount = Math.Round(LineNetAmount * TaxRate / 100m, 2, MidpointRounding.AwayFromZero);
        }
    }
}
