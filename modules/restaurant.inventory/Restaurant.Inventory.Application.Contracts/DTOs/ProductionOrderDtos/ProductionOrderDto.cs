using System;
using System.Collections.Generic;
using Volo.Abp.Application.Dtos;

namespace Restaurant.Inventory.Dtos.ProductionOrderDtos
{
    public class ProductionOrderDto : EntityDto<Guid>
    {
        public string ProductionNumber { get; set; } = string.Empty;

        public Guid OrganizationUnitId { get; set; }

        public Guid RecipeId { get; set; }

        public string RecipeName { get; set; } = string.Empty;

        public Guid OutputIngredientDefinitionId { get; set; }

        public string OutputIngredientName { get; set; } = string.Empty;

        public DateTime ProducedAt { get; set; }

        public decimal TargetQuantity { get; set; }

        public decimal ActualQuantity { get; set; }

        public decimal YieldLossQuantity { get; set; }

        public string PortionUnit { get; set; } = string.Empty;

        public decimal UnitCost { get; set; }

        public decimal TotalComponentCost { get; set; }

        public string Currency { get; set; } = string.Empty;

        public string? Notes { get; set; }

        public DateTime CreationTime { get; set; }

        public List<ProductionOrderLineDto> Lines { get; set; } = new();
    }
}
