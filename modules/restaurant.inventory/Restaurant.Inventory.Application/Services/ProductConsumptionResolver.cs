using Microsoft.Extensions.Logging;
using Restaurant.Inventory.Settings;
using Restaurant.Products.Entities;
using Restaurant.Products.Enums;
using Restaurant.Recipes;
using Restaurant.Recipes.Services;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Volo.Abp;
using Volo.Abp.DependencyInjection;
using Volo.Abp.Domain.Repositories;
using Volo.Abp.Settings;

namespace Restaurant.Inventory.Services
{
    /// <summary>
    /// bkz. REST-201: "bir ürün neyi tüketir" sorusunun TEK kaynağı. REST-200 ile bu soru artık iki
    /// yoldan cevaplanabiliyor (reçete ya da doğrudan stok bağlantısı); bu resolver o çatallanmayı
    /// tek bir yerde toplar - çağıranlar (bkz. OrderLineFiredEventHandler) iki yol olduğunu hiç bilmez.
    ///
    /// Dönüş değeri, ürünün TEK BİRİMİ satıldığında ihtiyaç duyulan miktardır (birim oran) -
    /// IngredientDefinitionId bazında, henüz hiçbir şubeye özel Ingredient stok kaydı
    /// oluşturulmadan/dokunulmadan. Çağıran, gerçek satılan miktarla çarpıp (line.Quantity) ve
    /// ilgili şubenin Ingredient kaydına (bkz. InventoryManager.GetOrCreateIngredientAsync)
    /// çevirmekten sorumludur - bu resolver'ın işi değildir (branch-materializasyonu bir envanter
    /// kaygısıdır, "ne gerekli" sorusu bir ürün/reçete kaygısıdır).
    /// </summary>
    public class ProductConsumptionResolver : ITransientDependency
    {
        private readonly IRepository<Product, Guid> _productRepository;
        private readonly IRepository<Recipe, Guid> _recipeRepository;
        private readonly RecipeManager _recipeManager;
        private readonly ISettingProvider _settingProvider;
        private readonly ILogger<ProductConsumptionResolver> _logger;

        public ProductConsumptionResolver(
            IRepository<Product, Guid> productRepository,
            IRepository<Recipe, Guid> recipeRepository,
            RecipeManager recipeManager,
            ISettingProvider settingProvider,
            ILogger<ProductConsumptionResolver> logger)
        {
            _productRepository = productRepository;
            _recipeRepository = recipeRepository;
            _recipeManager = recipeManager;
            _settingProvider = settingProvider;
            _logger = logger;
        }

        public async Task<Dictionary<Guid, (decimal Quantity, string UnitCode)>> ResolveAsync(Guid productId, Guid organizationUnitId)
        {
            var product = await _productRepository.GetAsync(productId);

            switch (product.StockMode)
            {
                case ProductStockMode.DirectStockLink:
                    // bkz. REST-200: bağlantı her zaman tek kalemlidir - StockQuantity/StockUnitCode
                    // "bu üründen 1 adet satılınca ne kadar düşer" oranını taşır.
                    return new Dictionary<Guid, (decimal, string)>
                    {
                        [product.StockIngredientDefinitionId!.Value] = (product.StockQuantity!.Value, product.StockUnitCode!)
                    };

                case ProductStockMode.None:
                    // Bilinçli bir tercih - hata DEĞİL, geçerli bir cevap (bkz. kuver, servis ücreti).
                    return new Dictionary<Guid, (decimal, string)>();

                case ProductStockMode.Recipe:
                default:
                    return await ResolveFromRecipeAsync(product, organizationUnitId);
            }
        }

        private async Task<Dictionary<Guid, (decimal, string)>> ResolveFromRecipeAsync(Product product, Guid organizationUnitId)
        {
            var recipe = await FindApplicableRecipeAsync(product.Id, organizationUnitId);

            if (recipe == null)
            {
                await HandleMissingRecipeAsync(product.Id);
                return new Dictionary<Guid, (decimal, string)>();
            }

            var result = new Dictionary<Guid, (decimal, string)>();
            await ExpandRecipeRequirementsAsync(recipe, numberOfUnits: 1m, result, new HashSet<Guid>(), depth: 0);
            return result;
        }

        /// <summary>
        /// Reçete şubeye özelse önce o, yoksa tenant geneli reçete geçerli olur (bkz. REST-134,
        /// Recipe.IsAvailableIn/IsTenantWide).
        /// </summary>
        private async Task<Recipe?> FindApplicableRecipeAsync(Guid productId, Guid organizationUnitId)
        {
            var candidates = await _recipeRepository.GetListAsync(
                r => r.OutputProductId == productId && r.IsActive,
                includeDetails: true);

            return candidates.FirstOrDefault(r => !r.IsTenantWide && r.IsAvailableIn(organizationUnitId))
                ?? candidates.FirstOrDefault(r => r.IsTenantWide);
        }

        /// <summary>
        /// Reçetesiz ürün politikası (REST-136): InventorySettings.RejectSaleWithoutRecipe true
        /// ise satış reddedilir; false (varsayılan) ise uyarı loglanıp boş sonuç dönülür (çağıran
        /// bu satır için malzeme düşümü yapmaz). Resolver sipariş bağlamından (OrderId) habersiz
        /// olduğundan - iki parametreli (productId, organizationUnitId) sözleşmeye bilerek sadık
        /// kalındı - log/istisna yalnızca ProductId taşır.
        /// </summary>
        private async Task HandleMissingRecipeAsync(Guid productId)
        {
            var shouldReject = await _settingProvider.GetAsync<bool>(InventorySettings.RejectSaleWithoutRecipe);

            if (shouldReject)
            {
                throw new BusinessException(InventoryErrorCodes.ProductHasNoActiveRecipeForSale)
                    .WithData("ProductId", productId);
            }

            _logger.LogWarning(
                "Product {ProductId} has no active recipe for this branch; stock was not consumed.",
                productId);
        }

        /// <summary>
        /// bkz. REST-174/REST-202: bir reçetenin (numberOfUnits kadarının) malzeme ihtiyacını
        /// accumulator'a ÖZYİNELEMELİ olarak ekler, IngredientDefinitionId bazında (henüz hiçbir
        /// Ingredient stok kaydı oluşturulmaz - bkz. sınıf dokümanı). Phantom alt reçeteler kendi
        /// bileşenlerine PATLATILIR; stoklanan alt reçeteler (referans verilen reçetenin KENDİ
        /// OutputIngredientDefinitionId'si dolu) bileşenlerine DOKUNMAZ - yalnızca ara ürünün
        /// kendi tanımı düşürülür.
        ///
        /// ancestorPath/depth, RecipeAppService.CalculateCostRecursiveAsync ile AYNI desendir -
        /// Create/Update zaten dairesel/aşırı derin referansları yapısal olarak reddettiğinden
        /// burası veri tutarsızlığına karşı SESSİZ bir son savunma hattıdır (satış akışını BLOKE
        /// ETMEMELİ - bir üretim hatasında müşteri siparişi satış anında patlamamalı).
        /// </summary>
        private async Task ExpandRecipeRequirementsAsync(
            Recipe recipe,
            decimal numberOfUnits,
            Dictionary<Guid, (decimal Quantity, string UnitCode)> accumulator,
            HashSet<Guid> ancestorPath,
            int depth)
        {
            const int maxDepth = 5;

            if (depth > maxDepth || !ancestorPath.Add(recipe.Id))
            {
                _logger.LogWarning(
                    "Recipe {RecipeId}: circular or excessively deep sub-recipe reference detected during consumption resolution; this branch was skipped.",
                    recipe.Id);
                return;
            }

            try
            {
                var quantities = _recipeManager.CalculateRequiredQuantities(recipe, numberOfUnits);
                var unitCodes = _recipeManager.GetRequiredIngredients(recipe);

                foreach (var (definitionId, quantity) in quantities)
                {
                    var unitCode = unitCodes[definitionId];

                    accumulator[definitionId] = accumulator.TryGetValue(definitionId, out var existing)
                        ? (existing.Quantity + quantity, unitCode)
                        : (quantity, unitCode);
                }

                // RecipeSubRecipe.Quantity, RecipeItem.Quantity ile AYNI konvansiyon: "üst reçetenin
                // BİR PortionSize partisi için gereken miktar" (bkz. RecipeManager.CalculateRequiredQuantities).
                var multiplier = numberOfUnits / recipe.PortionSize;

                foreach (var link in recipe.SubRecipes)
                {
                    var quantityUsed = link.Quantity * multiplier;

                    var subRecipe = await _recipeRepository.GetAsync(link.SubRecipeId);

                    if (subRecipe.OutputIngredientDefinitionId.HasValue)
                    {
                        var definitionId = subRecipe.OutputIngredientDefinitionId.Value;

                        accumulator[definitionId] = accumulator.TryGetValue(definitionId, out var existing)
                            ? (existing.Quantity + quantityUsed, subRecipe.PortionUnit)
                            : (quantityUsed, subRecipe.PortionUnit);
                    }
                    else
                    {
                        await ExpandRecipeRequirementsAsync(subRecipe, quantityUsed, accumulator, ancestorPath, depth + 1);
                    }
                }
            }
            finally
            {
                ancestorPath.Remove(recipe.Id);
            }
        }
    }
}
