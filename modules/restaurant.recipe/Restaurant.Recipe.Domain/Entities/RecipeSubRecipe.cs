using System;

namespace Restaurant.Recipes
{
    /// <summary>
    /// Bir reçetenin alt reçete olarak kullandığı başka bir reçeteye bağlantısı (bkz. REST-174).
    /// SubRecipeId her zaman doludur (dolaylı/özyinelemeli maliyet hesabı VE üretim emri - REST-175
    /// - için "nasıl yapılır" bilgisi hep gerekir).
    ///
    /// İKİ MODEL - artık burada bir bayrakla DEĞİL, referans verilen reçetenin KENDİ
    /// OutputIngredientDefinitionId'sinden türetilir (bkz. REST-202 - "tek doğruluk kaynağı"):
    /// - Phantom (alt reçetenin OutputIngredientDefinitionId'si null): stok kartı yok, her satışta
    ///   bileşenlerine PATLATILIR.
    /// - Stoklanan (alt reçetenin OutputIngredientDefinitionId'si dolu): ara ürünün kendi stok
    ///   kartı var - maliyet ve stok düşümü tıpkı normal bir RecipeItem gibi işler, alt reçetenin
    ///   Items'ı DEĞİL ara ürünün kendisi düşer.
    ///
    /// Her iki durumda da Quantity, alt reçetenin KENDİ PortionUnit'i cinsindendir (örtük - ayrı
    /// bir UnitCode alanı YOK); stoklanan alt reçetelerde bu PortionUnit'in ilgili
    /// IngredientDefinition için geçerli bir birim olduğu zaten reçete kaydedilirken doğrulanmıştır
    /// (bkz. RecipeAppService.ValidateAndSetOutputIngredientDefinitionAsync), bu yüzden burada
    /// ayrıca bir birim/tanım kopyası tutulmaz.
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
