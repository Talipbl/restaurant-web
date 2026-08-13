using System;

namespace Restaurant.Recipes.Dtos
{
    /// <summary>bkz. REST-177 - iki versiyon arasında miktarı/birimi değişen bir kalem.</summary>
    public class RecipeVersionItemChangeDto
    {
        public Guid IngredientDefinitionId { get; set; }
        public string IngredientName { get; set; }
        public decimal OldQuantity { get; set; }
        public string OldUnitCode { get; set; }
        public decimal NewQuantity { get; set; }
        public string NewUnitCode { get; set; }
        public decimal OldCost { get; set; }
        public decimal NewCost { get; set; }
    }
}
