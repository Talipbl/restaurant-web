using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;

namespace Restaurant.Recipes.Dtos
{
    public class CreateRecipeDto
    {
        [Required]
        public Guid ProductId { get; set; }

        public string Name { get; set; }

        public string Description { get; set; }

        [Required]
        [Range(0.01, double.MaxValue)]
        public decimal PortionSize { get; set; }

        [Required]
        [StringLength(20)]
        public string PortionUnit { get; set; } = "pcs";

        [Required]
        [MinLength(1)]
        public List<CreateRecipeItemDto> Items { get; set; }

        public List<Guid> SubrecipeIds { get; set; }

        /// <summary>
        /// Varsayılan (false): reçete o anki (ambient, X-OrganizationUnitId header'ı ile seçili)
        /// şubeye özel oluşturulur - client'ın hangi OU'yu hedeflediğini belirtmesine gerek yoktur/
        /// izin verilmez, sunucu her zaman ambient OU'yu kullanır.
        /// true: reçete tüm şubelerde geçerli (tenant geneli) oluşturulur - bu,
        /// RecipePermissions.Recipes.CreateForAllOrganizationUnits yetkisi gerektirir.
        /// </summary>
        public bool ApplyToAllOrganizationUnits { get; set; }
    }
}
