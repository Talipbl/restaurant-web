using System;
using System.Collections.Generic;
using Volo.Abp.Application.Dtos;

namespace Restaurant.Recipes.Dtos
{
    public class RecipeDto : EntityDto<Guid>
    {
        public Guid ProductId { get; set; }
        public string ProductName { get; set; } // Cross-module data
        public string Name { get; set; }
        public string Description { get; set; }
        public decimal PortionSize { get; set; }
        public string PortionUnit { get; set; }
        public bool IsActive { get; set; }

        public List<RecipeItemDto> Items { get; set; }

        public List<RecipeDto> Subrecipes {  get; set; }

        // Maliyet bilgisi (hesaplanmış)
        public decimal? CostPerPortion { get; set; }
        public string Currency { get; set; }

        public DateTime CreationTime { get; set; }
    }
}
