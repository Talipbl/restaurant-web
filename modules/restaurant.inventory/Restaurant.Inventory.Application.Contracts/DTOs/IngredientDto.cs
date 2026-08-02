using System;
using System.Collections.Generic;
using Volo.Abp.Application.Dtos;

namespace Restaurant.Inventory.Dtos
{
    public class IngredientDto : EntityDto<Guid>
    {
        public Guid IngredientDefinitionId { get; set; }

        public string Name { get; set; }

        public string Code { get; set; }

        public string Description { get; set; }

        // Base unit
        public string BaseUnitCode { get; set; }

        public string BaseUnitName { get; set; }

        public int BaseUnitType { get; set; }

        // Stock
        public decimal CurrentStock { get; set; }

        public decimal ReorderPoint { get; set; }

        public decimal? TargetStockLevel { get; set; }

        // Cost
        public decimal UnitCost { get; set; }

        public string Currency { get; set; }

        /// <summary>
        /// Fire oranı (%)
        /// </summary>
        public decimal WastePercentage { get; set; }

        // Calculated
        public decimal TotalValue { get; set; }

        public bool IsBelowReorderPoint { get; set; }

        // Supplier
        public Guid? PreferredSupplierId { get; set; }

        public int? LeadTimeDays { get; set; }

        public bool IsActive { get; set; }

        // Unit conversions
        public List<IngredientUnitConversionDto> UnitConversions { get; set; }

        public DateTime CreationTime { get; set; }
    }
}
