using System;
using System.Collections.Generic;
using System.Linq;
using Volo.Abp.Domain.Entities.Auditing;
using Volo.Abp.MultiTenancy;

namespace Restaurant.Recipes
{
    /// <summary>
    /// Bir <see cref="Recipe"/>'in KAPANMIŞ (artık geçerli olmayan) bir geçmiş halinin donmuş
    /// görüntüsü (bkz. REST-177). Bilerek YENİ bir Recipe satırı DEĞİL, ayrı bir aggregate -
    /// <see cref="Recipe"/> "canlı baş kayıt" olarak kalır (Recipe.Id hiç değişmez), bu sayede
    /// ProductConsumptionResolver.FindApplicableRecipeAsync'in "OutputProductId + IsActive" sorgusu
    /// hiç dokunulmadan doğru çalışmaya devam eder - versiyon bir Recipe satırı olsaydı aynı ürün
    /// için birden fazla aktif Recipe oluşur, o sorgu rastgele/yanlış versiyonu seçerdi.
    ///
    /// StockTransaction'ın Ingredient'e göre AYRI bir aggregate olması gibi: Recipe.GetAsync sık
    /// çağrılan yollarda (maliyet hesabı, sipariş event handler'ı) potansiyel olarak büyüyen
    /// versiyon geçmişini YÜKLEMEMEK için owned koleksiyon değil, kendi repository'si olan ayrı
    /// bir aggregate olarak modellenmiştir.
    ///
    /// Geçerlilik aralıkları BOŞLUKSUZ/ÇAKIŞMASIZDIR: bu satırın ValidTo'su bir sonraki versiyonun
    /// ValidFrom'una (o da yoksa Recipe.CurrentVersionValidFrom'a) eşittir - bkz.
    /// RecipeAppService.UpdateAsync'teki snapshot mantığı.
    ///
    /// Constructor'dan sonra hiçbir setter yok - StockTransaction/GoodsReceiptLine ile aynı
    /// "geçmişe dönük kayıt" felsefesi.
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
