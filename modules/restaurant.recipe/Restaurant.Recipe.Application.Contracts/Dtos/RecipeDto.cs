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

        /// <summary>bkz. REST-175 - null ise bu reçete üretim emrine konu olamaz / stoklanan alt reçete olarak kullanılamaz.</summary>
        public Guid? OutputIngredientDefinitionId { get; set; }

        /// <summary>Cross-module (Inventory) - OutputIngredientDefinitionId doluysa tanımın adı.</summary>
        public string? OutputIngredientDefinitionName { get; set; }

        // Maliyet bilgisi (hesaplanmış)
        public decimal? CostPerPortion { get; set; }
        public string Currency { get; set; }

        public DateTime CreationTime { get; set; }
    }
}
