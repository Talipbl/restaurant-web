using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;

namespace Restaurant.Products.Dtos
{
    public class CreateOrUpdateModifierGroupDto
    {
        [Required]
        public string Name { get; set; }

        [Required]
        public string Code { get; set; }

        public bool IsRequired { get; set; }

        /// <summary>Restaurant.Products.Enums.ModifierSelectionType (Single=1, Multi=2).</summary>
        [Required]
        public int SelectionType { get; set; }

        public int DisplayOrder { get; set; }

        public List<CreateOrUpdateModifierOptionDto> Options { get; set; } = new();
    }

    public class CreateOrUpdateModifierOptionDto
    {
        /// <summary>Var olan bir opsiyonu güncellerken doldurulur; yeni opsiyon için null/boş bırakılır.</summary>
        public Guid? Id { get; set; }

        [Required]
        public string Name { get; set; }

        public int DisplayOrder { get; set; }

        public List<CreateOrUpdateModifierIngredientDeltaDto> IngredientDeltas { get; set; } = new();
    }

    public class CreateOrUpdateModifierIngredientDeltaDto
    {
        [Required]
        public Guid IngredientDefinitionId { get; set; }

        public decimal DeltaQuantity { get; set; }

        [Required]
        public string UnitCode { get; set; }
    }
}
