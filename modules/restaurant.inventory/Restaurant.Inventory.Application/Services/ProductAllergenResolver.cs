using Restaurant.Inventory.Entities;
using Restaurant.Inventory.Repositories;
using Restaurant.Products.Entities;
using Restaurant.Recipes;
using Restaurant.Recipes.Repositories;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Volo.Abp.DependencyInjection;
using Volo.Abp.Domain.Repositories;

namespace Restaurant.Inventory.Services
{
    /// <summary>
    /// bkz. REST-179 - "bir ürünün alerjen/nutrisyon bilgisi nedir" sorusunun tek kaynağı.
    /// ProductConsumptionResolver (REST-201) ile AYNI şube-öncelikli reçete seçim mantığını
    /// kullanır (ticket'ın "AYNI mantık" şartı) ama amacı farklı olduğundan (miktar değil
    /// alerjen/nutrisyon) o sınıfa dokunulmadan AYRI bir sınıf olarak yazılmıştır.
    ///
    /// SONUÇ CANLI HESAPLANIR, hiçbir yerde CACHE'LENMEZ - "reçete değiştiğinde yeniden
    /// türetiliyor" kriteri bu sayede bayatlama riski olmadan karşılanır (bkz. REST-178'in
    /// aksine, burada ağırlıklı ortalama/geçmiş gerekmiyor - ucuz bir union+toplama).
    /// </summary>
    public class ProductAllergenResolver : ITransientDependency
    {
        /// <summary>bkz. RecipeAppService.DeriveAllergenInfoRecursiveAsync - AYNI derinlik sınırı.</summary>
        private const int MaxDepth = 5;

        private readonly IRepository<ProductVariant, Guid> _productVariantRepository;
        private readonly IRepository<ProductOrganizationUnit, Guid> _productOrganizationUnitRepository;
        private readonly IRecipeRepository _recipeRepository;
        private readonly IIngredientDefinitionRepository _ingredientDefinitionRepository;

        public ProductAllergenResolver(
            IRepository<ProductVariant, Guid> productVariantRepository,
            IRepository<ProductOrganizationUnit, Guid> productOrganizationUnitRepository,
            IRecipeRepository recipeRepository,
            IIngredientDefinitionRepository ingredientDefinitionRepository)
        {
            _productVariantRepository = productVariantRepository;
            _productOrganizationUnitRepository = productOrganizationUnitRepository;
            _recipeRepository = recipeRepository;
            _ingredientDefinitionRepository = ingredientDefinitionRepository;
        }

        public async Task<ProductAllergenResolution> ResolveAsync(Guid productVariantId, Guid organizationUnitId)
        {
            await _productVariantRepository.GetAsync(productVariantId);

            // bkz. ManualAllergenTags/ManualCrossContaminationNote XML doc - elle eklenen bilgi
            // türetilen taraf "bilinmiyor" olsa BİLE gösterilir/UNUTULMAZ.
            var manualInfo = (await _productOrganizationUnitRepository.GetListAsync(
                    x => x.ProductVariantId == productVariantId && x.OrganizationUnitId == organizationUnitId))
                .FirstOrDefault();

            var recipe = await FindApplicableRecipeAsync(productVariantId, organizationUnitId);

            if (recipe == null)
            {
                return new ProductAllergenResolution
                {
                    IsUnknown = true,
                    AllergenTags = manualInfo?.ManualAllergenTags ?? AllergenType.None,
                    CrossContaminationNote = manualInfo?.ManualCrossContaminationNote
                };
            }

            var derived = await DeriveAllergenInfoAsync(recipe, new HashSet<Guid>(), depth: 0);

            return new ProductAllergenResolution
            {
                IsUnknown = false,
                AllergenTags = derived.Tags | (manualInfo?.ManualAllergenTags ?? AllergenType.None),
                CrossContaminationNote = manualInfo?.ManualCrossContaminationNote,
                Calories = derived.Calories,
                Protein = derived.Protein,
                Fat = derived.Fat,
                Carbs = derived.Carbs
            };
        }

        /// <summary>bkz. ProductConsumptionResolver.FindApplicableRecipeAsync - BİREBİR AYNI mantık (ticket'ın "AYNI" şartı).</summary>
        private async Task<Recipe?> FindApplicableRecipeAsync(Guid productVariantId, Guid organizationUnitId)
        {
            var candidates = await _recipeRepository.GetListAsync(
                r => r.OutputProductVariantId == productVariantId && r.IsActive,
                includeDetails: true);

            return candidates.FirstOrDefault(r => !r.IsTenantWide && r.IsAvailableIn(organizationUnitId))
                ?? candidates.FirstOrDefault(r => r.IsTenantWide);
        }

        /// <summary>
        /// bkz. RecipeAppService.DeriveAllergenInfoRecursiveAsync - AYNI özyinelemeli desen
        /// (phantom patlatma / stoklanan doğrudan-okuma, ancestorPath döngü koruması), ama giriş
        /// noktası bir "satılan ürünün reçetesi" (dönüş = 1 birim SATILDIĞINDA'nın değerleri,
        /// ProductConsumptionResolver.ExpandRecipeRequirementsAsync'in numberOfUnits=1 konvansiyonuyla
        /// AYNI - recipe.PortionSize/PortionUnit "1 satış birimi" ile eşleniktir).
        /// </summary>
        private async Task<(AllergenType Tags, decimal? Calories, decimal? Protein, decimal? Fat, decimal? Carbs)> DeriveAllergenInfoAsync(
            Recipe recipe, HashSet<Guid> ancestorPath, int depth)
        {
            if (depth > MaxDepth || !ancestorPath.Add(recipe.Id))
            {
                // bkz. ProductConsumptionResolver.ExpandRecipeRequirementsAsync - Create/Update
                // zaten döngü/aşırı derinliği yapısal olarak reddeder, burası veri tutarsızlığına
                // karşı SESSİZ bir son savunma hattıdır (satış/menü görüntüleme akışını bloklamamalı).
                return (AllergenType.None, null, null, null, null);
            }

            try
            {
                var tags = AllergenType.None;
                decimal calories = 0, protein = 0, fat = 0, carbs = 0;
                bool caloriesUnknown = false, proteinUnknown = false, fatUnknown = false, carbsUnknown = false;

                var definitionIds = recipe.Items.Select(i => i.IngredientDefinitionId).Distinct().ToList();
                var definitions = definitionIds.Count > 0
                    ? (await _ingredientDefinitionRepository.GetListAsync(d => definitionIds.Contains(d.Id))).ToDictionary(d => d.Id)
                    : new Dictionary<Guid, IngredientDefinition>();

                foreach (var item in recipe.Items)
                {
                    var definition = definitions[item.IngredientDefinitionId];
                    var baseQuantity = definition.ConvertToBaseUnit(item.Quantity, item.UnitCode) / recipe.PortionSize;

                    tags |= definition.AllergenTags;

                    if (definition.CaloriesPerBaseUnit.HasValue) calories += baseQuantity * definition.CaloriesPerBaseUnit.Value; else caloriesUnknown = true;
                    if (definition.ProteinPerBaseUnit.HasValue) protein += baseQuantity * definition.ProteinPerBaseUnit.Value; else proteinUnknown = true;
                    if (definition.FatPerBaseUnit.HasValue) fat += baseQuantity * definition.FatPerBaseUnit.Value; else fatUnknown = true;
                    if (definition.CarbsPerBaseUnit.HasValue) carbs += baseQuantity * definition.CarbsPerBaseUnit.Value; else carbsUnknown = true;
                }

                foreach (var link in recipe.SubRecipes)
                {
                    var subRecipe = await _recipeRepository.GetAsync(link.SubRecipeId);
                    var quantityUsed = link.Quantity / recipe.PortionSize;

                    if (subRecipe.OutputIngredientDefinitionId.HasValue)
                    {
                        var definition = await _ingredientDefinitionRepository.GetAsync(subRecipe.OutputIngredientDefinitionId.Value);
                        var baseQuantity = definition.ConvertToBaseUnit(quantityUsed, subRecipe.PortionUnit);

                        tags |= definition.AllergenTags;

                        if (definition.CaloriesPerBaseUnit.HasValue) calories += baseQuantity * definition.CaloriesPerBaseUnit.Value; else caloriesUnknown = true;
                        if (definition.ProteinPerBaseUnit.HasValue) protein += baseQuantity * definition.ProteinPerBaseUnit.Value; else proteinUnknown = true;
                        if (definition.FatPerBaseUnit.HasValue) fat += baseQuantity * definition.FatPerBaseUnit.Value; else fatUnknown = true;
                        if (definition.CarbsPerBaseUnit.HasValue) carbs += baseQuantity * definition.CarbsPerBaseUnit.Value; else carbsUnknown = true;
                    }
                    else
                    {
                        var subResult = await DeriveAllergenInfoAsync(subRecipe, ancestorPath, depth + 1);

                        tags |= subResult.Tags;

                        if (subResult.Calories.HasValue) calories += quantityUsed * subResult.Calories.Value; else caloriesUnknown = true;
                        if (subResult.Protein.HasValue) protein += quantityUsed * subResult.Protein.Value; else proteinUnknown = true;
                        if (subResult.Fat.HasValue) fat += quantityUsed * subResult.Fat.Value; else fatUnknown = true;
                        if (subResult.Carbs.HasValue) carbs += quantityUsed * subResult.Carbs.Value; else carbsUnknown = true;
                    }
                }

                return (
                    tags,
                    caloriesUnknown ? null : calories,
                    proteinUnknown ? null : protein,
                    fatUnknown ? null : fat,
                    carbsUnknown ? null : carbs);
            }
            finally
            {
                ancestorPath.Remove(recipe.Id);
            }
        }
    }

    public class ProductAllergenResolution
    {
        public bool IsUnknown { get; set; }
        public AllergenType AllergenTags { get; set; }
        public string? CrossContaminationNote { get; set; }
        public decimal? Calories { get; set; }
        public decimal? Protein { get; set; }
        public decimal? Fat { get; set; }
        public decimal? Carbs { get; set; }
    }
}
