using Restaurant.Products.Enums;
using Restaurant.Products.Services;
using System;
using System.Collections.Generic;
using Volo.Abp.Application.Dtos;

namespace Restaurant.Products.Dtos
{
    public class ModifierGroupDto : EntityDto<Guid>
    {
        public string Name { get; set; }

        public string Code { get; set; }

        public bool IsRequired { get; set; }

        /// <summary>bkz. <see cref="ModifierSelectionType"/></summary>
        public int SelectionType { get; set; }

        public int DisplayOrder { get; set; }

        public bool IsActive { get; set; }

        public List<ModifierOptionDto> Options { get; set; } = new();
    }

    public class ModifierOptionDto : EntityDto<Guid>
    {
        public string Name { get; set; }

        public int DisplayOrder { get; set; }

        public List<ModifierIngredientDeltaDto> IngredientDeltas { get; set; } = new();

        /// <summary>
        /// Bu alan yalnızca ürünün belirli bir şube bağlamında çözümlendiği <see cref="IProductsAppService.GetModifierGroupsForBranchAsync"/> yanıtında doludur;
        /// düz tanım listelemede (GetListAsync/GetAsync) her zaman 0'dır.
        /// </summary>
        public decimal ExtraCharge { get; set; }
    }

    public class ModifierIngredientDeltaDto
    {
        public Guid IngredientDefinitionId { get; set; }

        public string IngredientDefinitionName { get; set; }

        /// <summary>Pozitif = ekle, negatif = azalt/çıkar.</summary>
        public decimal DeltaQuantity { get; set; }

        public string UnitCode { get; set; }
    }
}
