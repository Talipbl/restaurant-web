using System;

namespace Restaurant.Recipes
{
    /// <summary>
    /// Bir <see cref="RecipeVersion"/>'ın donmuş anındaki tek bir malzeme kalemi - <see cref="RecipeItem"/>'ın
    /// salt-okunur kopyası (bkz. REST-177). Kapanmış bir dönemi temsil ettiğinden hiçbir setter yok.
    /// </summary>
    public class RecipeVersionItem
    {
        public Guid Id { get; private set; }

        public Guid IngredientDefinitionId { get; private set; }

        public decimal Quantity { get; private set; }

        public string UnitCode { get; private set; }

        public string? Notes { get; private set; }

        private RecipeVersionItem() { }

        internal RecipeVersionItem(Guid id, Guid ingredientDefinitionId, decimal quantity, string unitCode, string? notes)
        {
            Id = id;
            IngredientDefinitionId = ingredientDefinitionId;
            Quantity = quantity;
            UnitCode = unitCode;
            Notes = notes;
        }
    }
}
