using System;
using Volo.Abp;

namespace Restaurant.Recipes
{
    /// <summary>
    /// Bir reçetenin alt reçete olarak kullandığı başka bir reçeteye bağlantısı (bkz. REST-174).
    /// SubRecipeId her zaman doludur (dolaylı/özyinelemeli maliyet hesabı VE gelecekteki üretim
    /// emri - REST-175 - için "nasıl yapılır" bilgisi hep gerekir).
    ///
    /// İKİ MODEL - IsStockTracked ayırt eder:
    /// - Phantom (false): stok kartı yok, her satışta bileşenlerine PATLATILIR. Quantity, alt
    ///   reçetenin KENDİ PortionUnit'i cinsindendir (örtük - ayrı bir UnitCode alanı YOK); ör.
    ///   alt reçete PortionUnit="g" ise Quantity=200 demek "200g" demektir.
    /// - Stoklanan (true): ara ürünün kendi stok kartı (IngredientDefinitionId, REST-175 üretim
    ///   emriyle doldurulur) var - maliyet ve stok düşümü tıpkı normal bir RecipeItem gibi
    ///   IngredientDefinition'ın birimleri (UnitCode) üzerinden işler, alt reçetenin Items'ı
    ///   DEĞİL ara ürünün kendisi düşer.
    /// </summary>
    public class RecipeSubRecipe
    {
        public Guid Id { get; private set; }

        /// <summary>FK -> Recipe.Id. Alt reçetenin nasıl yapıldığını tanımlayan reçete.</summary>
        public Guid SubRecipeId { get; private set; }

        public bool IsStockTracked { get; private set; }

        /// <summary>Yalnızca IsStockTracked=true iken dolu - ara ürünün kendi stok kartı (tenant geneli tanım).</summary>
        public Guid? IngredientDefinitionId { get; private set; }

        /// <summary>
        /// Phantom: alt reçetenin PortionUnit'i cinsinden (örtük). Stoklanan: UnitCode cinsinden.
        /// Her iki durumda da "üst reçetenin BİR PortionSize partisi için gereken miktar" anlamına
        /// gelir - RecipeItem.Quantity ile aynı konvansiyon (bkz. RecipeManager.CalculateRequiredQuantities).
        /// </summary>
        public decimal Quantity { get; private set; }

        /// <summary>Yalnızca IsStockTracked=true iken dolu (IngredientDefinition'ın birimlerinden biri). Phantom'da null - birim örtük olarak alt reçetenin PortionUnit'idir.</summary>
        public string? UnitCode { get; private set; }

        public int DisplayOrder { get; private set; }

        public string? Notes { get; private set; }

        private RecipeSubRecipe() { }

        internal RecipeSubRecipe(
            Guid id,
            Guid subRecipeId,
            decimal quantity,
            bool isStockTracked,
            Guid? ingredientDefinitionId,
            string? unitCode,
            string? notes = null,
            int displayOrder = 0)
        {
            Id = id;
            SubRecipeId = subRecipeId;
            SetQuantity(quantity);
            IsStockTracked = isStockTracked;

            if (isStockTracked)
            {
                if (!ingredientDefinitionId.HasValue)
                {
                    throw new BusinessException(RecipeErrorCodes.StockTrackedSubRecipeRequiresIngredientDefinition);
                }

                if (string.IsNullOrWhiteSpace(unitCode))
                {
                    throw new BusinessException(RecipeErrorCodes.StockTrackedSubRecipeRequiresUnitCode);
                }

                IngredientDefinitionId = ingredientDefinitionId;
                UnitCode = unitCode;
            }
            else
            {
                if (ingredientDefinitionId.HasValue || !string.IsNullOrWhiteSpace(unitCode))
                {
                    throw new BusinessException(RecipeErrorCodes.PhantomSubRecipeCannotHaveIngredientDefinition);
                }

                IngredientDefinitionId = null;
                UnitCode = null;
            }

            Notes = notes;
            DisplayOrder = displayOrder;
        }

        public void SetQuantity(decimal quantity)
        {
            if (quantity <= 0)
            {
                throw new ArgumentException("Quantity must be positive");
            }

            Quantity = quantity;
        }

        public void SetNotes(string? notes)
        {
            Notes = notes;
        }

        public void SetDisplayOrder(int order)
        {
            DisplayOrder = order;
        }
    }
}
