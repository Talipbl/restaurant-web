using System;
using System.ComponentModel.DataAnnotations;

namespace Restaurant.Inventory.Dtos.ProductionOrderDtos
{
    public class CreateProductionOrderDto
    {
        [Required]
        public Guid RecipeId { get; set; }

        /// <summary>Planlanan/teorik üretim miktarı (Recipe.PortionUnit cinsinden) - bileşen ihtiyacı BUNDAN hesaplanır.</summary>
        [Required]
        [Range(0.0001, double.MaxValue)]
        public decimal TargetQuantity { get; set; }

        /// <summary>Fiilen elde edilen miktar (Recipe.PortionUnit cinsinden) - ara ürünün stoğuna giren miktar BUDUR.</summary>
        [Required]
        [Range(0.0001, double.MaxValue)]
        public decimal ActualQuantity { get; set; }

        [StringLength(ProductionOrderConsts.MaxNotesLength)]
        public string? Notes { get; set; }
    }
}
