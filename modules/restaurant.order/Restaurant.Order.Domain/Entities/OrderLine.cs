using System;
using Microsoft.EntityFrameworkCore;
using Volo.Abp;

namespace Restaurant.Order.Entities
{
    /// <summary>
    /// Order'ın owned koleksiyonu; kendi başına repository'si yok, yaşam döngüsü Order'a bağlı
    /// (bkz. IngredientUnitConversion - aynı desen). Id, DB tarafından üretilir (OwnsMany + ValueGeneratedOnAdd).
    ///
    /// [Owned]: bkz. Payment.cs üstündeki açıklama - Order'da birden fazla owned koleksiyon
    /// (Lines + Payments) olduğunda EF Core'un convention-based keşfi non-deterministik biçimde
    /// bunlardan birini "owned olmayan" sayabiliyor; [Owned] bunu kesin olarak engelliyor.
    /// </summary>
    [Owned]
    public class OrderLine
    {
        public int Id { get; private set; }

        public Guid ProductId { get; private set; }

        public decimal Quantity { get; private set; }

        public decimal UnitPrice { get; private set; }

        /// <summary>
        /// Satış anında ProductOrganizationUnit.Cost'tan donmuş birim maliyet (bkz.
        /// OrderManager.AddLineAsync). Null, "hesaplanmamış/geçersiz" anlamına gelir - 0 ile
        /// karıştırılmamalı (ProductOrganizationUnit.Cost ile aynı gerekçe).
        /// </summary>
        public decimal? UnitCost { get; private set; }

        public decimal LineTotal { get; private set; }

        private OrderLine() { }

        internal OrderLine(Guid productId, decimal quantity, decimal unitPrice, decimal? unitCost = null)
        {
            ProductId = productId;
            SetQuantityCore(quantity);
            SetUnitPriceCore(unitPrice);
            UnitCost = unitCost;
            RecalculateLineTotal();
        }

        internal void SetQuantity(decimal quantity)
        {
            SetQuantityCore(quantity);
            RecalculateLineTotal();
        }

        internal void SetUnitPrice(decimal unitPrice)
        {
            SetUnitPriceCore(unitPrice);
            RecalculateLineTotal();
        }

        private void SetQuantityCore(decimal quantity)
        {
            if (quantity <= 0)
            {
                throw new BusinessException(OrderErrorCodes.QuantityMustBePositive)
                    .WithData("Quantity", quantity);
            }

            Quantity = quantity;
        }

        private void SetUnitPriceCore(decimal unitPrice)
        {
            if (unitPrice < 0)
            {
                throw new BusinessException(OrderErrorCodes.UnitPriceCannotBeNegative)
                    .WithData("UnitPrice", unitPrice);
            }

            UnitPrice = unitPrice;
        }

        private void RecalculateLineTotal()
        {
            LineTotal = Quantity * UnitPrice;
        }
    }
}
