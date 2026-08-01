using System;
using Volo.Abp;

namespace Restaurant.Order.Entities
{
    /// <summary>
    /// Order'ın owned koleksiyonu; kendi başına repository'si yok, yaşam döngüsü Order'a bağlı
    /// (bkz. IngredientUnitConversion - aynı desen). Id, DB tarafından üretilir (OwnsMany + ValueGeneratedOnAdd).
    /// </summary>
    public class OrderLine
    {
        public int Id { get; private set; }

        public Guid ProductId { get; private set; }

        public decimal Quantity { get; private set; }

        public decimal UnitPrice { get; private set; }

        public decimal LineTotal { get; private set; }

        private OrderLine() { }

        internal OrderLine(Guid productId, decimal quantity, decimal unitPrice)
        {
            ProductId = productId;
            SetQuantityCore(quantity);
            SetUnitPriceCore(unitPrice);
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
