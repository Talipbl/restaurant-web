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
        /// Null ise tenant geneli (herkese açık) reçete; dolu ise yalnızca bu şubeye özel.
        /// </summary>
        public Guid? OrganizationUnitId { get; set; }

        /// <summary>
        /// Cross-module (Identity) - OrganizationUnitId doluysa şube adı.
        /// </summary>
        public string? OrganizationUnitName { get; set; }

        public List<RecipeItemDto> Items { get; set; }

        public List<RecipeDto> Subrecipes {  get; set; }

        // Maliyet bilgisi (hesaplanmış)
        public decimal? CostPerPortion { get; set; }
        public string Currency { get; set; }

        public DateTime CreationTime { get; set; }
    }
}
