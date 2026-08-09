using System;
using System.ComponentModel.DataAnnotations;

namespace Restaurant.Recipes.Dtos
{
    public class CreateRecipeSubRecipeDto
    {
        [Required]
        public Guid SubRecipeId { get; set; }

        [Required]
        [Range(0.0001, double.MaxValue)]
        public decimal Quantity { get; set; }

        public bool IsStockTracked { get; set; }

        /// <summary>IsStockTracked=true iken zorunlu - ara ürünün kendi stok kartı (bkz. domain doğrulaması).</summary>
        public Guid? IngredientDefinitionId { get; set; }

        /// <summary>IsStockTracked=true iken zorunlu. Phantom'da gönderilmemeli - birim örtük olarak alt reçetenin PortionUnit'idir.</summary>
        [StringLength(10)]
        public string? UnitCode { get; set; }

        public string? Notes { get; set; }

        public int DisplayOrder { get; set; }
    }
}
