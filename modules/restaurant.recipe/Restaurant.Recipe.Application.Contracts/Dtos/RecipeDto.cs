using System;
using System.Collections.Generic;

namespace Restaurant.Recipe.Dtos
{
    public class RecipeDto
    {
        public Guid Id { get; set; }
        public Guid ProductId { get; set; }
        public string ProductName { get; set; } // Cross-module data
        public string Name { get; set; }
        public string Description { get; set; }
        public decimal PortionSize { get; set; }
        public string PortionUnit { get; set; }
        public bool IsActive { get; set; }

        public List<RecipeItemDto> Items { get; set; }

        // Maliyet bilgisi (hesaplanmış)
        public decimal? CostPerPortion { get; set; }
        public string Currency { get; set; }

        public DateTime CreationTime { get; set; }
    }
}
