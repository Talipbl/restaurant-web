using System;

namespace Restaurant.Recipes
{
    /// <summary>
    /// Bir <see cref="RecipeVersion"/>'ın donmuş anındaki tek bir alt reçete bağlantısı - <see cref="RecipeSubRecipe"/>'ın
    /// salt-okunur kopyası (bkz. REST-177). Kapanmış bir dönemi temsil ettiğinden hiçbir setter yok.
    /// </summary>
    public class RecipeVersionSubRecipe
    {
        public Guid Id { get; private set; }

        /// <summary>FK -> Recipe.Id (o anki alt reçete). Alt reçetenin KENDİSİ silinemez (bkz. RecipeSubRecipe), bu yüzden geçmişe dönük olarak da güvenle referans verilebilir.</summary>
        public Guid SubRecipeId { get; private set; }

        public decimal Quantity { get; private set; }

        public string? Notes { get; private set; }

        private RecipeVersionSubRecipe() { }

        internal RecipeVersionSubRecipe(Guid id, Guid subRecipeId, decimal quantity, string? notes)
        {
            Id = id;
            SubRecipeId = subRecipeId;
            Quantity = quantity;
            Notes = notes;
        }
    }
}
