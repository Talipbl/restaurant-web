using System;
using System.Collections.Generic;
using System.Linq;
using Volo.Abp.Domain.Entities.Auditing;
using Volo.Abp.MultiTenancy;

namespace Restaurant.Recipes
{
    /// <summary>
    /// Bir <see cref="Recipe"/>'in KAPANMIŞ bir geçmiş halinin donmuş görüntüsü. Ayrı bir aggregate'tir,
    /// yeni Recipe satırı DEĞİL: Recipe.Id hiç değişmez ve "OutputProductId + IsActive" sorgusu
    /// (ProductConsumptionResolver.FindApplicableRecipeAsync) tek aktif reçete bulur. Owned koleksiyon
    /// da değildir, ki sık çağrılan Recipe.GetAsync büyüyen versiyon geçmişini yüklemesin.
    ///
    /// Geçerlilik aralıkları BOŞLUKSUZ/ÇAKIŞMASIZDIR: ValidTo bir sonraki versiyonun ValidFrom'una
    /// (yoksa Recipe.CurrentVersionValidFrom'a) eşittir (bkz. RecipeAppService.UpdateAsync).
    /// Constructor'dan sonra setter yoktur: geçmişe dönük kayıttır.
    /// </summary>
    public class RecipeVersion : FullAuditedAggregateRoot<Guid>, IMultiTenant
    {
        public Guid RecipeId { get; private set; }

        /// <summary>Bu dönemde Recipe.CurrentVersionNumber'ın değeriydi (1'den başlar).</summary>
        public int VersionNumber { get; private set; }

        public DateTime ValidFrom { get; private set; }

        public DateTime ValidTo { get; private set; }

        public decimal PortionSize { get; private set; }

        public string PortionUnit { get; private set; }

        /// <summary>bkz. Recipe.OutputIngredientDefinitionId - bu dönemdeki değerin donmuş kopyası.</summary>
        public Guid? OutputIngredientDefinitionId { get; private set; }

        public Guid? TenantId { get; private set; }

        public List<RecipeVersionItem> Items { get; private set; }

        public List<RecipeVersionSubRecipe> SubRecipes { get; private set; }

        protected RecipeVersion()
        {
            Items = new List<RecipeVersionItem>();
            SubRecipes = new List<RecipeVersionSubRecipe>();
        }

        public RecipeVersion(
            Guid id,
            Guid recipeId,
            int versionNumber,
            DateTime validFrom,
            DateTime validTo,
            decimal portionSize,
            string portionUnit,
            Guid? outputIngredientDefinitionId,
            IEnumerable<RecipeItem> items,
            IEnumerable<RecipeSubRecipe> subRecipes
        ) : base(id)
        {
            RecipeId = recipeId;
            VersionNumber = versionNumber;
            ValidFrom = validFrom;
            ValidTo = validTo;
            PortionSize = portionSize;
            PortionUnit = portionUnit;
            OutputIngredientDefinitionId = outputIngredientDefinitionId;

            Items = items
                .Select(i => new RecipeVersionItem(Guid.NewGuid(), i.IngredientDefinitionId, i.Quantity, i.UnitCode, i.Notes))
                .ToList();

            SubRecipes = subRecipes
                .Select(sr => new RecipeVersionSubRecipe(Guid.NewGuid(), sr.SubRecipeId, sr.Quantity, sr.Notes))
                .ToList();
        }
    }
}
