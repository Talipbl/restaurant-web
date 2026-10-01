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
    /// Bir malzemenin alerjen/nutrisyon etiketi (elle) ya da bir reçetenin yapısı
    /// değiştiğinde, bundan etkilenen VE çıktısı bir IngredientDefinition olan (dolayısıyla o
    /// tanımın kendi AllergenTags/nutrisyon alanlarını yazan) TÜM reçetelerin ASENKRON yeniden
    /// hesaplanması.
    /// </summary>
    public class RecalculateIngredientAllergenInfoJob : AsyncBackgroundJob<RecalculateIngredientAllergenInfoJobArgs>, ITransientDependency
    {
        /// <summary>bkz. RecalculateRecipeCostsJob.MaxChainDepth - aynı gerekçe/değer.</summary>
        private const int MaxChainDepth = 5;

        private readonly IRecipeRepository _recipeRepository;
        private readonly RecipeAppService _recipeAppService;
        private readonly IFeatureChecker _featureChecker;

        public RecalculateIngredientAllergenInfoJob(IRecipeRepository recipeRepository, RecipeAppService recipeAppService, IFeatureChecker featureChecker)
        {
            _recipeRepository = recipeRepository;
            _recipeAppService = recipeAppService;
            _featureChecker = featureChecker;
        }

        public override async Task ExecuteAsync(RecalculateIngredientAllergenInfoJobArgs args)
        {
            // bkz. RecalculateRecipeCostsJob İLE AYNI gerekçe (REST-262) - sessizce atla.
            if (!await _featureChecker.IsEnabledAsync(RecipeFeatures.GroupName))
            {
                return;
            }

            var affectedRecipeIds = await FindAffectedIngredientOutputRecipeIdsAsync(
                args.IngredientDefinitionIds.Distinct(), args.RecipeIds.Distinct());

            // SIRA önemli - bir ara ürünün etiketi kendisini kullanan üst
            // reçeteyi de etkileyebilir. affectedRecipeIds ziyaret sırasına (artan derinlik) göre
            // döner, bu yüzden burada SIRAYLA işlenir - liste HashSet'e DÖNÜŞTÜRÜLMEZ.
            foreach (var recipeId in affectedRecipeIds)
            {
                try
                {
                    await _recipeAppService.RecomputeIngredientAllergenInfoInternalAsync(recipeId);
                }
                catch (Exception ex)
                {
                    // Bir reçetedeki hata diğerlerini engellemesin; log + devam.
                    Logger.LogWarning(
                        ex,
                        "RecalculateIngredientAllergenInfoJob: {RecipeId} reçetesinin alerjen/nutrisyon bilgisi yeniden hesaplanamadı, diğer reçetelerle devam ediliyor.",
                        recipeId);
                }
            }
        }

        /// <summary>
        /// İki tohum kümesinden (değişen malzeme tanımları + doğrudan değişen reçeteler) TEK bir
        /// BFS ile yukarı yürür (bkz. RecalculateRecipeCostsJob.FindAffectedProductRecipeIdsAsync
        /// İLE AYNI iskelet), ama sonucu ziyaret SIRASINI koruyan bir liste olarak döner - hedef
        /// filtre burada `OutputIngredientDefinitionId.HasValue`.
        /// </summary>
        private async Task<List<Guid>> FindAffectedIngredientOutputRecipeIdsAsync(
            IEnumerable<Guid> ingredientDefinitionIds, IEnumerable<Guid> recipeIds)
        {
            var affectedRecipeIds = new List<Guid>();
            var visited = new HashSet<Guid>();
            var queue = new Queue<(Recipe Recipe, int Depth)>();

            foreach (var ingredientDefinitionId in ingredientDefinitionIds)
            {
                var directUsers = await _recipeRepository.GetListByIngredientDefinitionIdAsync(
                    ingredientDefinitionId, isActive: true);

                foreach (var recipe in directUsers)
                {
                    queue.Enqueue((recipe, 0));
                }
            }

            foreach (var recipeId in recipeIds)
            {
                // DB'deki hali zaten YENİ yapıyı yansıtıyor, dolayısıyla
                // doğrudan derinlik-0 olarak kuyruğa girer (ingredientDefinitionId üzerinden ilk
                // hop'a gerek yok).
                var recipe = await _recipeRepository.FindAsync(recipeId);
                if (recipe != null)
                {
                    queue.Enqueue((recipe, 0));
                }
            }

            while (queue.Count > 0)
            {
                var (recipe, depth) = queue.Dequeue();

                if (!visited.Add(recipe.Id) || depth > MaxChainDepth)
                {
                    continue;
                }

                var parentsToVisit = await _recipeRepository.GetListBySubRecipeIdAsync(recipe.Id);

                if (recipe.OutputIngredientDefinitionId.HasValue)
                {
                    affectedRecipeIds.Add(recipe.Id);

                    // "hem satılan hem malzeme" kalıbı (ör. Ekmek): bir stoklanan
                    // ara ürün çoğunlukla SubRecipe bağlantısıyla DEĞİL, doğrudan bir Item olarak
                    // (RecipeItem.IngredientDefinitionId = bu tanımın id'si) kullanılır - yalnızca
                    // GetListBySubRecipeIdAsync ile yukarı yürümek bu zinciri KAÇIRIR, bu yüzden
                    // çıktı tanımını DOĞRUDAN Item olarak kullanan reçeteler AYRICA eklenir.
                    var itemUsers = await _recipeRepository.GetListByIngredientDefinitionIdAsync(
                        recipe.OutputIngredientDefinitionId.Value, isActive: true);
                    parentsToVisit = parentsToVisit.Concat(itemUsers).ToList();
                }

                foreach (var parent in parentsToVisit)
                {
                    if (!visited.Contains(parent.Id))
                    {
                        queue.Enqueue((parent, depth + 1));
                    }
                }
            }

            return affectedRecipeIds;
        }
    }
}
