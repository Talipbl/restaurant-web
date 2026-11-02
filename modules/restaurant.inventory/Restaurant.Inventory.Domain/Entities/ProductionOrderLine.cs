using System;
using Microsoft.EntityFrameworkCore;
using Volo.Abp;

namespace Restaurant.Inventory.Entities
{
    /// <summary>
    /// <see cref="ProductionOrder"/>'in owned satırları. Belge oluşturulduktan sonra değiştirilemez.
    /// Üretilen ürünün üretimi sırasında kullanılan malzemelerin miktar ve maliyetlerini içerir.
    /// </summary>
    [Owned]
    public class ProductionOrderLine
    {
        public int Id { get; private set; }

        /// <summary>
        /// Satırın her veritabanında aynı kalan kimliği. <see cref="Id"/> her veritabanında ayrı
        /// üretilir; kutuda yazılan satır bulutta bu anahtarla bulunur. Satır oluşturulurken bir kez
        /// üretilir ve değişmez.
        /// </summary>
        public Guid LineKey { get; private set; }

        public Guid IngredientDefinitionId { get; private set; }

        /// <summary>NetQuantity/GrossQuantity'nin ifade edildiği birim (reçetedeki RecipeItem.UnitCode ile aynı).</summary>
        public string UnitCode { get; private set; }

        public decimal NetQuantity { get; private set; }

        /// <summary>Üretim anında Ingredient.WasteRate'ten alınan anlık görüntü (%).</summary>
        public decimal WasteRate { get; private set; }

        public decimal GrossQuantity { get; private set; }

        /// <summary>Tüketim anındaki gerçek Ingredient.UnitCost (base unit başına) - bkz. StockTransaction.UnitCost.</summary>
        public decimal UnitCost { get; private set; }

        public decimal TotalCost { get; private set; }

        private ProductionOrderLine() { }

        internal ProductionOrderLine(
            Guid ingredientDefinitionId,
            string unitCode,
            decimal netQuantity,
            decimal wasteRate,
            decimal grossQuantity,
            decimal unitCost,
            decimal totalCost)
        {
            LineKey = Guid.NewGuid();
            if (netQuantity <= 0)
            {
                throw new BusinessException(InventoryErrorCodes.ProductionQuantityMustBePositive)
                    .WithData("NetQuantity", netQuantity);
            }

            IngredientDefinitionId = ingredientDefinitionId;
            UnitCode = Check.NotNullOrWhiteSpace(unitCode, nameof(unitCode), ProductionOrderConsts.MaxUnitCodeLength);
            NetQuantity = netQuantity;
            WasteRate = wasteRate;
            GrossQuantity = grossQuantity;
            UnitCost = unitCost;
            TotalCost = totalCost;
        }
    }
}
