using System;
using System.Collections.Generic;
using Volo.Abp.Application.Dtos;

namespace Restaurant.Recipes.Dtos
{
    public class RecipeDto : EntityDto<Guid>
    {
        /// <summary>bkz. REST-202/203 - reçetenin çıktısı satılan bir ürün varyantıysa dolu. OutputIngredientDefinitionId ile en fazla biri dolu olabilir.</summary>
        public Guid? OutputProductVariantId { get; set; }

        /// <summary>Cross-module data - yalnızca OutputProductVariantId doluysa.</summary>
        public string? OutputProductName { get; set; }
        public string Name { get; set; }
        public string Description { get; set; }
        public decimal PortionSize { get; set; }
        public string PortionUnit { get; set; }
        public bool IsActive { get; set; }
        public int CurrentVersionNumber { get; set; }
        public DateTime CurrentVersionValidFrom { get; set; }

        /// <summary>
        /// Boşsa tenant geneli (tüm şubelerde geçerli) reçete; dolu ise yalnızca listelenen
        /// şube(ler)de geçerli.
        /// </summary>
        public List<Guid> OrganizationUnitIds { get; set; } = new();

        /// <summary>
        /// Cross-module (Identity) - OrganizationUnitIds'e karşılık gelen şube adları (aynı sırada).
        /// </summary>
        public List<string> OrganizationUnitNames { get; set; } = new();

        public List<RecipeItemDto> Items { get; set; }

        public List<RecipeSubRecipeDto> SubRecipes { get; set; } = new();

        /// <summary>bkz. REST-175/REST-202 - null ise bu reçete üretim emrine konu olamaz / stoklanan alt reçete olarak kullanılamaz. OutputProductVariantId ile en fazla biri dolu olabilir.</summary>
        public Guid? OutputIngredientDefinitionId { get; set; }

        /// <summary>Cross-module (Inventory) - OutputIngredientDefinitionId doluysa tanımın adı.</summary>
        public string? OutputIngredientDefinitionName { get; set; }

        // Maliyet bilgisi (hesaplanmış) - yalnızca çıktısı ProductVariant olan reçeteler için anlamlıdır (bkz. REST-202/203).
        public decimal? CostPerPortion { get; set; }
        public string Currency { get; set; }

        public DateTime CreationTime { get; set; }
    }
}
