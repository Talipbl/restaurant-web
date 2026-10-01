using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;

namespace Restaurant.Recipes.Dtos
{
    public class CreateRecipeDto
    {
        /// <summary>
        /// bkz. REST-202/203: reçetenin çıktısı satılan bir ürün varyantıysa dolu. OutputIngredientDefinitionId
        /// ile en fazla biri dolu olabilir; ikisi de null ise bu reçete phantom bir demettir, yalnızca
        /// başka bir reçetede alt reçete olarak kullanılabilir.
        /// </summary>
        public Guid? OutputProductVariantId { get; set; }

        /// <summary>bkz. Recipe.Name - opsiyonel, boş bırakılırsa ürün adı kullanılabilir.</summary>
        public string? Name { get; set; }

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
        /// bkz. REST-175/REST-202: bu reçete üretildiğinde stoğa girecek Inventory.IngredientDefinition.
        /// OutputProductVariantId ile en fazla biri dolu olabilir. Yalnızca bu reçete başka bir reçetede
        /// stoklanan alt reçete olarak kullanılacaksa veya doğrudan üretim emrine konu olacaksa
        /// gereklidir; diğer durumlarda null bırakılabilir.
        /// </summary>
        public Guid? OutputIngredientDefinitionId { get; set; }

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
