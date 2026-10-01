using System;
using System.Collections.Generic;
using Volo.Abp.Application.Dtos;

namespace Restaurant.Inventory.Dtos.IngredientDtos
{
    public class IngredientDto : EntityDto<Guid>
    {
        public Guid IngredientDefinitionId { get; set; }

        public string Name { get; set; }

        public string Code { get; set; }

        public string Description { get; set; }

        public string BaseUnitCode { get; set; }

        public string BaseUnitName { get; set; }

        public int BaseUnitType { get; set; }

        /// <summary>
        /// Kör sayım sırasında (şube donmuşken) ViewSystemStock izni olmayan kullanıcı için null döner. 0 ≠ gizli (bkz. ProductOrganizationUnit.Cost presedanı).
        /// </summary>
        public decimal? CurrentStock { get; set; }

        public decimal ReorderPoint { get; set; }

        public decimal? TargetStockLevel { get; set; }

        public decimal UnitCost { get; set; }

        public string Currency { get; set; }

        /// <summary>
        /// Fire oranı (%)
        /// </summary>
        public decimal WastePercentage { get; set; }

        /// <summary>
        /// CurrentStock ile aynı gizlilik kuralı.
        /// </summary>
        public decimal? TotalValue { get; set; }

        /// <summary>
        /// CurrentStock ile aynı gizlilik kuralı (evet/hayır de olsa dolaylı miktar bilgisi taşır).
        /// </summary>
        public bool? IsBelowReorderPoint { get; set; }

        public Guid? PreferredSupplierId { get; set; }

        public int? LeadTimeDays { get; set; }

        public bool IsActive { get; set; }

        /// <summary>
        /// Bu hammadde tanımının stok kaydı bulunan şubeler.
        /// </summary>
        public List<Guid> OrganizationUnitIds { get; set; } = new();

        public List<IngredientUnitConversionDto> UnitConversions { get; set; }

        /// <summary>
        /// AllergenType enum değer adları.
        /// bkz. <see cref="AllergenType"/>
        /// </summary>
        public List<string> AllergenNames { get; set; } = new();

        public decimal? CaloriesPerBaseUnit { get; set; }
        public decimal? ProteinPerBaseUnit { get; set; }
        public decimal? FatPerBaseUnit { get; set; }
        public decimal? CarbsPerBaseUnit { get; set; }

        public DateTime CreationTime { get; set; }
    }
}
