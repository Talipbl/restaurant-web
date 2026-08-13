using System;
using System.ComponentModel.DataAnnotations;

namespace Restaurant.Inventory.Dtos.ProductionOrderDtos
{
    /// <summary>Üretimi onaylamadan önce bileşen ihtiyacını (ve tahmini maliyeti) göstermek için - stok DEĞİŞTİRİLMEZ.</summary>
    public class PreviewProductionOrderDto
    {
        [Required]
        public Guid RecipeId { get; set; }

        [Required]
        [Range(0.0001, double.MaxValue)]
        public decimal TargetQuantity { get; set; }
    }
}
