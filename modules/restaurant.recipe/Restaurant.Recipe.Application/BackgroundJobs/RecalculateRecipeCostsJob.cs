using Microsoft.Extensions.Logging;
using Restaurant.Recipes.BackgroundJobs;
using Restaurant.Recipes.Features;
using Restaurant.Recipes.Repositories;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Volo.Abp.BackgroundJobs;
using Volo.Abp.DependencyInjection;
using Volo.Abp.Features;

namespace Restaurant.Recipes.Services
{
    /// <summary>
    /// Malzeme birim maliyeti değiştiğinde (senkron olarak yazılan
    /// IngredientCostHistory'nin yanı sıra) reçete/ürün maliyet snapshot'larının ASENKRON yeniden
    /// hesaplanması. Mal kabul/transfer/üretim/manuel düzenleme işlemleri bu job'ı TEK seferde,
    /// o işlemde gerçekten değişen tüm IngredientDefinitionId'lerle kuyruğa bırakır (bkz.
    /// RecalculateRecipeCostsJobArgs) - kullanıcı isteğini bloklamaz.
    /// </summary>
    public class RecalculateRecipeCostsJob : AsyncBackgroundJob<RecalculateRecipeCostsJobArgs>, ITransientDependency
    {
        /// <summary>
        /// Alt reçete zincirinde yukarı doğru (üst reçetelere) yürünürken döngü/aşırı derinliğe
        /// karşı savunma hattı - `visited` kümesi zaten döngüleri engeller, bu yalnızca ek bir
        /// üst sınır (bkz. RecipeAppService.CalculateCostRecursiveAsync'teki aynı değer).
        /// </summary>
        private const int MaxChainDepth = 5;

        private readonly IRecipeRepository _recipeRepository;
        private readonly RecipeAppService _recipeAppService;
        private readonly IFeatureChecker _featureChecker;

        public RecalculateRecipeCostsJob(IRecipeRepository recipeRepository, RecipeAppService recipeAppService, IFeatureChecker featureChecker)
        {
            _recipeRepository = recipeRepository;
            _recipeAppService = recipeAppService;
            _featureChecker = featureChecker;
        }

        public override async Task ExecuteAsync(RecalculateRecipeCostsJobArgs args)
        {

            // Özellik kontrolü: Reçete maliyet hesaplamaları özelliği etkin değilse, işleme devam etmeyin.
            if (!await _featureChecker.IsEnabledAsync(RecipeFeatures.GroupName))
            {
                return;
            }

            var affectedRecipeIds = new HashSet<Guid>();

            foreach (var ingredientDefinitionId in args.IngredientDefinitionIds.Distinct())
            {
                affectedRecipeIds.UnionWith(await FindAffectedProductRecipeIdsAsync(ingredientDefinitionId));
            }

            foreach (var recipeId in affectedRecipeIds)
            {
                try
                {
                    await _recipeAppService.UpdateProductCostFromRecipeInternalAsync(recipeId);
                }
                catch (Exception ex)
                {
                    // Bir reçetedeki hata (ör. stok eksik) diğerlerinin hesaplanmasını engellemesin; log + devam.
                    Logger.LogWarning(
                        ex,
                        "RecalculateRecipeCostsJob: {RecipeId} reçetesinin maliyeti yeniden hesaplanamadı, diğer reçetelerle devam ediliyor.",
                        recipeId);
                }
            }
        }

        /// <summary>
        /// Verilen malzeme tanımını DOĞRUDAN kullanan reçetelerden başlayıp, alt reçete olarak
        /// kullanıldığı ZİNCİR boyunca yukarı doğru yürüyerek (bkz. IRecipeRepository.
        /// GetListBySubRecipeIdAsync) ulaşılan, çıktısı Product olan (dolayısıyla
        /// ProductOrganizationUnit.Cost yazan) TÜM reçetelerin id kümesini döner.
        /// </summary>
        private async Task<HashSet<Guid>> FindAffectedProductRecipeIdsAsync(Guid ingredientDefinitionId)
        {
            var affectedProductRecipeIds = new HashSet<Guid>();
            var visited = new HashSet<Guid>();
            var queue = new Queue<(Recipe Recipe, int Depth)>();

            var directUsers = await _recipeRepository.GetListByIngredientDefinitionIdAsync(
                ingredientDefinitionId, isActive: true);

            foreach (var recipe in directUsers)
            {
                queue.Enqueue((recipe, 0));
            }

            while (queue.Count > 0)
            {
                var (recipe, depth) = queue.Dequeue();

                if (!visited.Add(recipe.Id) || depth > MaxChainDepth)
                {
                    continue;
                }

                if (recipe.OutputProductVariantId.HasValue)
                {
                    affectedProductRecipeIds.Add(recipe.Id);
                }

                var parentRecipes = await _recipeRepository.GetListBySubRecipeIdAsync(recipe.Id);
                foreach (var parent in parentRecipes)
                {
                    if (!visited.Contains(parent.Id))
                    {
                        queue.Enqueue((parent, depth + 1));
                    }
                }
            }

            return affectedProductRecipeIds;
        }
    }
}
