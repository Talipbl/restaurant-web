using System;

namespace Restaurant.Recipes
{
    /// <summary>
    /// Bir reçetenin alt reçete olarak kullandığı başka bir reçeteye bağlantısı. SubRecipeId her
    /// zaman doludur: maliyet hesabı ve üretim emri için "nasıl yapılır" bilgisi gerekir.
    ///
    /// İKİ MODEL, referans verilen reçetenin KENDİ OutputIngredientDefinitionId'sinden türetilir:
    /// - Phantom (null): stok kartı yok, her satışta bileşenlerine PATLATILIR.
    /// - Stoklanan (dolu): ara ürünün kendi stok kartı var; maliyet ve stok düşümü bir RecipeItem
    ///   gibi işler, alt reçetenin Items'ı DEĞİL ara ürün düşer.
    ///
    /// Quantity alt reçetenin KENDİ PortionUnit'i cinsindendir; birimin tanım için geçerliliği
    /// reçete kaydedilirken doğrulanır (RecipeAppService.ValidateAndSetOutputIngredientDefinitionAsync).
    /// </summary>
    public class RecipeSubRecipe
    {
        public Guid Id { get; private set; }

        /// <summary>FK -> Recipe.Id. Alt reçetenin nasıl yapıldığını tanımlayan reçete.</summary>
        public Guid SubRecipeId { get; private set; }

        /// <summary>
        /// Üst reçetenin BİR PortionSize partisi için gereken miktar - alt reçetenin KENDİ
        /// PortionUnit'i cinsinden. RecipeItem.Quantity ile aynı konvansiyon (bkz.
        /// RecipeManager.CalculateRequiredQuantities).
        /// </summary>
        public decimal Quantity { get; private set; }

        public int DisplayOrder { get; private set; }

        public string? Notes { get; private set; }

        private RecipeSubRecipe() { }

        internal RecipeSubRecipe(
            Guid id,
            Guid subRecipeId,
            decimal quantity,
            string? notes = null,
            int displayOrder = 0)
        {
            Id = id;
            SubRecipeId = subRecipeId;
            SetQuantity(quantity);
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
