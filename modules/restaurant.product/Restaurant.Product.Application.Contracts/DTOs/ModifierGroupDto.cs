using System;
using System.Collections.Generic;
using Volo.Abp.Application.Dtos;

namespace Restaurant.Products.Dtos
{
    /// <summary>bkz. REST-183 - paylaşılan master data; ürünlere ATANIR (bkz. ProductModifierGroupAssignment), varyanttan bağımsız.</summary>
    public class ModifierGroupDto : EntityDto<Guid>
    {
        public string Name { get; set; }

        public string Code { get; set; }

        public bool IsRequired { get; set; }

        /// <summary>Restaurant.Products.Enums.ModifierSelectionType (Single=1, Multi=2) - Contracts katmanında int (OrderDto.ServiceType ile AYNI desen).</summary>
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
        /// bkz. REST-183b - fiyat artık tenant-geneli tanımın parçası DEĞİL, şubeye özel (bkz.
        /// ModifierOptionOrganizationUnit). Bu alan yalnızca ürünün belirli bir şube bağlamında
        /// çözümlendiği IProductsAppService.GetModifierGroupsForBranchAsync yanıtında doludur;
        /// düz tanım listelemede (GetListAsync/GetAsync) her zaman 0'dır.
        /// </summary>
        public decimal ExtraCharge { get; set; }
    }

    public class ModifierIngredientDeltaDto
    {
        public Guid IngredientDefinitionId { get; set; }

        /// <summary>Cross-module (Restaurant.Inventory) - gösterim için.</summary>
        public string IngredientDefinitionName { get; set; }

        /// <summary>Pozitif = ekle, negatif = azalt/çıkar (bkz. ModifierIngredientDelta).</summary>
        public decimal DeltaQuantity { get; set; }

        public string UnitCode { get; set; }
    }
}
