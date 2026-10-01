using System;

namespace Restaurant.Recipes.Dtos
{
    /// <summary>bkz. REST-177 - versiyon geçmişi listesindeki tek bir satır (özet, kalemler dahil değil).</summary>
    public class RecipeVersionSummaryDto
    {
        public Guid Id { get; set; }
        public int VersionNumber { get; set; }
        public DateTime ValidFrom { get; set; }
        public DateTime? ValidTo { get; set; }
        public int ItemCount { get; set; }
        public int SubRecipeCount { get; set; }
    }
}
