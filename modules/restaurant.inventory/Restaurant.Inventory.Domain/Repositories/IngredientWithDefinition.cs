using Restaurant.Inventory.Entities;

namespace Restaurant.Inventory.Repositories
{
    /// <summary>
    /// Ingredient (şube stok kaydı) ile tenant geneli IngredientDefinition (tanım) eşleşmesi.
    /// Liste/lookup sorgularının SQL seviyesinde join ile filtrelenip sıralanabilmesi için kullanılır.
    /// </summary>
    public class IngredientWithDefinition
    {
        public Ingredient Ingredient { get; }
        public IngredientDefinition Definition { get; }

        public IngredientWithDefinition(Ingredient ingredient, IngredientDefinition definition)
        {
            Ingredient = ingredient;
            Definition = definition;
        }
    }
}
