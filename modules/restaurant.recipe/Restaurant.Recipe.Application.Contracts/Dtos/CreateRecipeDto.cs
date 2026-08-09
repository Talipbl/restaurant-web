using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;

namespace Restaurant.Recipes.Dtos
{
    public class CreateRecipeDto
    {
        [Required]
        public Guid ProductId { get; set; }

        [Required]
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

        public List<CreateRecipeSubRecipeDto> SubRecipes { get; set; } = new();

        /// <summary>
        /// null (varsayılan): reçete o anki (ambient, X-OrganizationUnitId header'ı ile seçili)
        /// tek şubeye özel oluşturulur - client'ın hangi OU'yu hedeflediğini belirtmesine gerek
        /// yoktur, sunucu her zaman ambient OU'yu kullanır; ek yetki gerekmez.
        /// Boş liste ([]): reçete tüm şubelerde geçerli (tenant geneli) oluşturulur.
        /// Dolu liste: reçete yalnızca listelenen şube(ler)de geçerli olur.
        /// null dışındaki her durum RecipePermissions.Recipes.CreateForAllOrganizationUnits
        /// yetkisi gerektirir (kendi ambient şubenden başka/daha fazla şube belirtmek, tek
        /// şubeli varsayılanın ötesine geçen bir yetkidir).
        /// </summary>
        public List<Guid>? OrganizationUnitIds { get; set; }
    }
}
