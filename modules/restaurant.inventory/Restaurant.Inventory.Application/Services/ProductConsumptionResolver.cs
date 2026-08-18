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
    /// bkz. REST-183/184 - ProductConsumptionResolver.ResolveAsync'in istek nesnesi. SelectedModifierOptionIds
    /// boş bırakılabilir (modifier'sız çağrı, REST-183 öncesi davranışla AYNI sonucu verir).
    /// </summary>
    public class ProductConsumptionRequest
    {
        public Guid ProductVariantId { get; set; }

        public Guid OrganizationUnitId { get; set; }

        public List<Guid> SelectedModifierOptionIds { get; set; } = new();
    }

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
        private readonly IRepository<ProductVariant, Guid> _productVariantRepository;
        private readonly IRepository<Recipe, Guid> _recipeRepository;
        private readonly IRepository<ModifierOption, Guid> _modifierOptionRepository;
        private readonly IRepository<ProductComponent, Guid> _productComponentRepository;
        private readonly RecipeManager _recipeManager;
        private readonly ISettingProvider _settingProvider;
        private readonly ILogger<ProductConsumptionResolver> _logger;

        public ProductConsumptionResolver(
            IRepository<ProductVariant, Guid> productVariantRepository,
            IRepository<Recipe, Guid> recipeRepository,
            IRepository<ModifierOption, Guid> modifierOptionRepository,
            IRepository<ProductComponent, Guid> productComponentRepository,
            RecipeManager recipeManager,
            ISettingProvider settingProvider,
            ILogger<ProductConsumptionResolver> logger)
        {
            _productVariantRepository = productVariantRepository;
            _recipeRepository = recipeRepository;
            _modifierOptionRepository = modifierOptionRepository;
            _productComponentRepository = productComponentRepository;
            _recipeManager = recipeManager;
            _settingProvider = settingProvider;
            _logger = logger;
        }

        /// <summary>
        /// bkz. REST-183/184 - imza, tek bir productVariantId/organizationUnitId çiftinden bir
        /// istek nesnesine genişletildi (SelectedModifierOptionIds dahil) - bu genişleme REST-184
        /// (kombo) ile PAYLAŞILAN tek seferlik bir değişiklik.
        /// </summary>
        public async Task<Dictionary<Guid, (decimal Quantity, string UnitCode)>> ResolveAsync(ProductConsumptionRequest request)
        {
            var result = new Dictionary<Guid, (decimal, string)>();
            await ResolveVariantAsync(request.ProductVariantId, request.OrganizationUnitId, 1m, result, new HashSet<Guid>(), depth: 0);

            if (request.SelectedModifierOptionIds.Count > 0)
            {
                await ApplyModifierIngredientDeltasAsync(result, request.SelectedModifierOptionIds);
            }

            return result;
        }

        /// <summary>
        /// bkz. REST-184 - bir ProductVariant'ın (numberOfUnits kadarının) tüketimini accumulator'a
        /// ÖZYİNELEMELİ olarak ekler. `variantAncestorPath`/`depth`, ExpandRecipeRequirementsAsync'in
        /// Recipe.Id bazlı `ancestorPath`'inden TAMAMEN AYRI, ProductVariant.Id bazlı İKİNCİ bir
        /// koruma katmanıdır - iç içe geçmiş reçete-özyinelemesi ile kombo-özyinelemesi birbirine
        /// karışmaz. Aynı felsefe: satış akışını bloke etme, sessiz son savunma hattı (yazma-zamanı
        /// doğrulama - bkz. ProductVariantsAppService.SetComponentsAsync - zaten çoğu döngüyü engeller).
        /// </summary>
        private async Task ResolveVariantAsync(
            Guid productVariantId,
            Guid organizationUnitId,
            decimal numberOfUnits,
            Dictionary<Guid, (decimal Quantity, string UnitCode)> accumulator,
            HashSet<Guid> variantAncestorPath,
            int depth)
        {
            const int maxDepth = 5;

            if (depth > maxDepth || !variantAncestorPath.Add(productVariantId))
            {
                _logger.LogWarning(
                    "ProductVariant {ProductVariantId}: circular or excessively deep composite reference detected during consumption resolution; this branch was skipped.",
                    productVariantId);
                return;
            }

            try
            {
                var variant = await _productVariantRepository.GetAsync(productVariantId);

                switch (variant.StockMode)
                {
                    // bkz. REST-200: bağlantı her zaman tek kalemlidir - StockQuantity/StockUnitCode
                    // "bu varyanttan 1 adet satılınca ne kadar düşer" oranını taşır.
                    case ProductStockMode.DirectStockLink:
                        var definitionId = variant.StockIngredientDefinitionId!.Value;
                        var quantity = variant.StockQuantity!.Value * numberOfUnits;

                        accumulator[definitionId] = accumulator.TryGetValue(definitionId, out var existingDirect)
                            ? (existingDirect.Quantity + quantity, variant.StockUnitCode!)
                            : (quantity, variant.StockUnitCode!);
                        break;

                    // Bilinçli bir tercih - hata DEĞİL, geçerli bir cevap (bkz. kuver, servis ücreti).
                    case ProductStockMode.None:
                        break;

                    // bkz. REST-184 - kombo/set menü: bileşenler AYRI ProductVariant'lardır, her biri
                    // KENDİ StockMode'una göre (Recipe/DirectStockLink/hatta iç içe Composite) özyinelemeli çözülür.
                    case ProductStockMode.Composite:
                        var components = await _productComponentRepository.GetListAsync(c => c.ProductVariantId == productVariantId);

                        foreach (var component in components)
                        {
                            await ResolveVariantAsync(
                                component.ComponentProductVariantId,
                                organizationUnitId,
                                component.Quantity * numberOfUnits,
                                accumulator,
                                variantAncestorPath,
                                depth + 1);
                        }
                        break;

                    // Recipe (varsayılan)
                    default:
                        var recipe = await FindApplicableRecipeAsync(variant.Id, organizationUnitId);

                        if (recipe == null)
                        {
                            await HandleMissingRecipeAsync(variant.Id);
                            break;
                        }

                        await ExpandRecipeRequirementsAsync(recipe, numberOfUnits, accumulator, new HashSet<Guid>(), depth: 0);
                        break;
                }
            }
            finally
            {
                variantAncestorPath.Remove(productVariantId);
            }
        }

        /// <summary>
        /// bkz. REST-183 - seçili modifier opsiyonlarının reçeteye etkisini (ekleme/azaltma
        /// delta'sı) temel tüketim sözlüğüne UYGULAR. Azaltma delta'sı, o ingredient için
        /// sözlükteki MEVCUT miktarla clamp'lenir (max(0, mevcut+delta)) - reçetede/sözlükte hiç
        /// olmayan bir malzemeyi negatife düşürmek NO-OP'tur (ticket'ın "çıkarma reçetedeki
        /// miktarla sınırlanır" kararı). Sıfıra düşen bir kalem sözlükten TAMAMEN silinir - 0
        /// miktarlı bir tüketim kaydı anlamsızdır.
        /// </summary>
        private async Task ApplyModifierIngredientDeltasAsync(
            Dictionary<Guid, (decimal Quantity, string UnitCode)> result,
            List<Guid> selectedOptionIds)
        {
            var selectedOptions = await _modifierOptionRepository.GetListAsync(
                o => selectedOptionIds.Contains(o.Id), includeDetails: true);

            foreach (var option in selectedOptions)
            {
                foreach (var delta in option.IngredientDeltas)
                {
                    var currentQuantity = result.TryGetValue(delta.IngredientDefinitionId, out var existing)
                        ? existing.Quantity
                        : 0m;

                    var newQuantity = Math.Max(0, currentQuantity + delta.DeltaQuantity);

                    if (newQuantity > 0)
                    {
                        result[delta.IngredientDefinitionId] = (newQuantity, delta.UnitCode);
                    }
                    else
                    {
                        result.Remove(delta.IngredientDefinitionId);
                    }
                }
            }
        }

        /// <summary>
        /// Reçete şubeye özelse önce o, yoksa tenant geneli reçete geçerli olur (bkz. REST-134,
        /// Recipe.IsAvailableIn/IsTenantWide).
        /// </summary>
        private async Task<Recipe?> FindApplicableRecipeAsync(Guid productVariantId, Guid organizationUnitId)
        {
            var candidates = await _recipeRepository.GetListAsync(
                r => r.OutputProductVariantId == productVariantId && r.IsActive,
                includeDetails: true);

            return candidates.FirstOrDefault(r => !r.IsTenantWide && r.IsAvailableIn(organizationUnitId))
                ?? candidates.FirstOrDefault(r => r.IsTenantWide);
        }

        /// <summary>
        /// Reçetesiz ürün politikası (REST-136): InventorySettings.RejectSaleWithoutRecipe true
        /// ise satış reddedilir; false (varsayılan) ise uyarı loglanıp boş sonuç dönülür (çağıran
        /// bu satır için malzeme düşümü yapmaz). Resolver sipariş bağlamından (OrderId) habersiz
        /// olduğundan - iki parametreli (productVariantId, organizationUnitId) sözleşmeye bilerek
        /// sadık kalındı - log/istisna yalnızca ProductVariantId taşır.
        /// </summary>
        private async Task HandleMissingRecipeAsync(Guid productVariantId)
        {
            var shouldReject = await _settingProvider.GetAsync<bool>(InventorySettings.RejectSaleWithoutRecipe);

            if (shouldReject)
            {
                throw new BusinessException(InventoryErrorCodes.ProductHasNoActiveRecipeForSale)
                    .WithData("ProductVariantId", productVariantId);
            }

            _logger.LogWarning(
                "ProductVariant {ProductVariantId} has no active recipe for this branch; stock was not consumed.",
                productVariantId);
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
