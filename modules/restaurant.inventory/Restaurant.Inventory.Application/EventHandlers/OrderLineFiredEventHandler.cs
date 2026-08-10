using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Logging;
using Restaurant.Inventory.Localization;
using Restaurant.Inventory.Repositories;
using Restaurant.Inventory.Services;
using Restaurant.Inventory.Settings;
using Restaurant.Order.Etos;
using Restaurant.Recipes;
using Restaurant.Recipes.Services;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Volo.Abp;
using Volo.Abp.DependencyInjection;
using Volo.Abp.Domain.Repositories;
using Volo.Abp.EventBus;
using Volo.Abp.Settings;

namespace Restaurant.Inventory.EventHandlers
{
    /// <summary>
    /// Sipariş satırları mutfağa gönderildiğinde (OrderLineFiredEto) satırlardaki ürünlerin
    /// reçeteleri çözülüp gerekli malzeme miktarı hesaplanır ve şubenin stoğundan düşülür
    /// (bkz. REST-104/135/192). Handler, yayınlandığı unit of work ile aynı UOW içinde SENKRON
    /// çalışır (onUnitOfWorkComplete:false, bkz. REST-103) - burada fırlatılan istisna, satırları
    /// mutfağa gönderen işlemi de geri alır. Yeniden teslimat (redelivery) söz konusu olmadığından
    /// (senkron çağrı, event bus kuyruğu yok) ayrı bir idempotency tablosuna gerek yoktur - Order
    /// tarafındaki geçiş kontrolü (yalnızca New -> InKitchen) zaten aynı satırın iki kez
    /// ateşlenmesini engeller.
    /// Stok düşümü İKİ AŞAMALIDIR: (1) tüm satırların TOPLAM ihtiyacı TEK seferde kontrol edilir
    /// (atomiklik/verimlilik), (2) asıl düşüm SATIR BAZINDA yapılır - her StockTransaction kendi
    /// OrderLineId'sini taşır ki ileride bu satır tek başına Zayi'ye çevrildiğinde (REST-137)
    /// yalnızca o satırın tükettiği miktar geri alınabilsin.
    /// </summary>
    public class OrderLineFiredEventHandler : ILocalEventHandler<OrderLineFiredEto>, ITransientDependency
    {
        private readonly IRepository<Recipe, Guid> _recipeRepository;
        private readonly IIngredientRepository _ingredientRepository;
        private readonly RecipeManager _recipeManager;
        private readonly InventoryManager _inventoryManager;
        private readonly ISettingProvider _settingProvider;
        private readonly IStringLocalizer<InventoryResource> _localizer;
        private readonly ILogger<OrderLineFiredEventHandler> _logger;

        public OrderLineFiredEventHandler(
            IRepository<Recipe, Guid> recipeRepository,
            IIngredientRepository ingredientRepository,
            RecipeManager recipeManager,
            InventoryManager inventoryManager,
            ISettingProvider settingProvider,
            IStringLocalizer<InventoryResource> localizer,
            ILogger<OrderLineFiredEventHandler> logger)
        {
            _recipeRepository = recipeRepository;
            _ingredientRepository = ingredientRepository;
            _recipeManager = recipeManager;
            _inventoryManager = inventoryManager;
            _settingProvider = settingProvider;
            _localizer = localizer;
            _logger = logger;
        }

        public async Task HandleEventAsync(OrderLineFiredEto eventData)
        {
            var (lineRequirements, combinedRequirements) = await CalculateRequirementsAsync(eventData);

            if (combinedRequirements.Count == 0)
            {
                return;
            }

            await EnsureStockAvailableAsync(combinedRequirements);

            foreach (var (orderLineId, requirements) in lineRequirements)
            {
                foreach (var (ingredientId, (quantity, unitCode)) in requirements)
                {
                    await _inventoryManager.ConsumeStockAsync(
                        ingredientId,
                        quantity,
                        unitCode,
                        StockTransactionType.Sale,
                        referenceNumber: eventData.OrderNumber,
                        notes: _localizer["Note:Sale", eventData.OrderNumber].Value,
                        orderLineId: orderLineId);
                }
            }
        }

        /// <summary>
        /// Satırlardaki her ürün için geçerli reçeteyi bulur, RecipeManager ile (alt reçeteler
        /// dahil, bkz. ExpandRecipeRequirementsAsync) malzeme ihtiyacını (somut Ingredient.Id
        /// bazında) hesaplar. Satır bazlı (lineRequirements) VE toplam (combinedRequirements, ön
        /// kontrol için) olmak üzere iki görünüm döner.
        /// </summary>
        private async Task<(
            Dictionary<int, Dictionary<Guid, (decimal Quantity, string UnitCode)>> LineRequirements,
            Dictionary<Guid, (decimal Quantity, string UnitCode)> CombinedRequirements)>
            CalculateRequirementsAsync(OrderLineFiredEto eventData)
        {
            var lineRequirements = new Dictionary<int, Dictionary<Guid, (decimal Quantity, string UnitCode)>>();
            var combinedRequirements = new Dictionary<Guid, (decimal Quantity, string UnitCode)>();

            foreach (var line in eventData.Lines)
            {
                var recipe = await FindApplicableRecipeAsync(line.ProductId, eventData.OrganizationUnitId);

                if (recipe == null)
                {
                    await HandleMissingRecipeAsync(eventData.OrderId, line.ProductId);
                    continue;
                }

                var perLine = new Dictionary<Guid, (decimal Quantity, string UnitCode)>();
                await ExpandRecipeRequirementsAsync(
                    recipe, line.Quantity, eventData.OrganizationUnitId, perLine, new HashSet<Guid>(), depth: 0);

                foreach (var (ingredientId, (quantity, unitCode)) in perLine)
                {
                    combinedRequirements[ingredientId] = combinedRequirements.TryGetValue(ingredientId, out var existing)
                        ? (existing.Quantity + quantity, unitCode)
                        : (quantity, unitCode);
                }

                lineRequirements[line.OrderLineId] = perLine;
            }

            return (lineRequirements, combinedRequirements);
        }

        /// <summary>
        /// bkz. REST-174: bir reçetenin (numberOfPortions kadarının) malzeme ihtiyacını accumulator'a
        /// ÖZYİNELEMELİ olarak ekler. İKİ MODEL: Phantom alt reçeteler (IsStockTracked=false) kendi
        /// bileşenlerine PATLATILIR (özyinelemeli çağrı); Stoklanan alt reçeteler (IsStockTracked=true)
        /// bileşenlerine DOKUNMAZ - yalnızca ara ürünün KENDİ stok kartı (IngredientDefinitionId)
        /// düşürülür, tıpkı normal bir RecipeItem gibi. Bu ayrım olmadan satışta malzeme ya çift
        /// tüketilir (ikisi de düşerse) ya da hiç düşmez.
        ///
        /// ancestorPath/depth, RecipeAppService.CalculateCostRecursiveAsync ile AYNI desendir -
        /// Create/Update zaten dairesel/aşırı derin referansları yapısal olarak reddettiğinden
        /// (bkz. EnsureNoCircularOrExcessiveDepthSubRecipeReferencesAsync) burası veri
        /// tutarsızlığına karşı SESSİZ bir son savunma hattıdır (satış akışını BLOKE ETMEMELİ -
        /// bir üretim hatasında müşteri siparişi satış anında patlamamalı).
        /// </summary>
        private async Task ExpandRecipeRequirementsAsync(
            Recipe recipe,
            decimal numberOfPortions,
            Guid organizationUnitId,
            Dictionary<Guid, (decimal Quantity, string UnitCode)> accumulator,
            HashSet<Guid> ancestorPath,
            int depth)
        {
            const int maxDepth = 5;

            if (depth > maxDepth || !ancestorPath.Add(recipe.Id))
            {
                _logger.LogWarning(
                    "Recipe {RecipeId}: circular or excessively deep sub-recipe reference detected during stock consumption expansion; this branch was skipped.",
                    recipe.Id);
                return;
            }

            try
            {
                var quantities = _recipeManager.CalculateRequiredQuantities(recipe, numberOfPortions);
                var unitCodes = _recipeManager.GetRequiredIngredients(recipe);

                foreach (var (definitionId, quantity) in quantities)
                {
                    var unitCode = unitCodes[definitionId];
                    var ingredient = await _inventoryManager.GetOrCreateIngredientAsync(definitionId, organizationUnitId);

                    accumulator[ingredient.Id] = accumulator.TryGetValue(ingredient.Id, out var existing)
                        ? (existing.Quantity + quantity, unitCode)
                        : (quantity, unitCode);
                }

                // RecipeSubRecipe.Quantity, RecipeItem.Quantity ile AYNI konvansiyon: "üst reçetenin
                // BİR PortionSize partisi için gereken miktar" (bkz. RecipeManager.CalculateRequiredQuantities).
                var multiplier = numberOfPortions / recipe.PortionSize;

                foreach (var link in recipe.SubRecipes)
                {
                    var quantityUsed = link.Quantity * multiplier;

                    // bkz. REST-202: phantom/stoklanan ayrımı artık linkte değil, referans verilen
                    // reçetenin KENDİ OutputIngredientDefinitionId'sinde - tek doğruluk kaynağı.
                    var subRecipe = await _recipeRepository.GetAsync(link.SubRecipeId);

                    if (subRecipe.OutputIngredientDefinitionId.HasValue)
                    {
                        var ingredient = await _inventoryManager.GetOrCreateIngredientAsync(subRecipe.OutputIngredientDefinitionId.Value, organizationUnitId);

                        accumulator[ingredient.Id] = accumulator.TryGetValue(ingredient.Id, out var existing)
                            ? (existing.Quantity + quantityUsed, subRecipe.PortionUnit)
                            : (quantityUsed, subRecipe.PortionUnit);
                    }
                    else
                    {
                        await ExpandRecipeRequirementsAsync(subRecipe, quantityUsed, organizationUnitId, accumulator, ancestorPath, depth + 1);
                    }
                }
            }
            finally
            {
                ancestorPath.Remove(recipe.Id);
            }
        }

        private async Task EnsureStockAvailableAsync(Dictionary<Guid, (decimal Quantity, string UnitCode)> combinedRequirements)
        {
            if (await _settingProvider.GetAsync<bool>(InventorySettings.AllowNegativeStock))
            {
                return;
            }

            var availability = await _inventoryManager.CheckStockAvailabilityAsync(combinedRequirements);

            var insufficientItems = availability
                .Where(x => !x.Value.IsAvailable)
                .Select(x => x.Key)
                .ToList();

            if (insufficientItems.Count > 0)
            {
                var ingredientNames = await _ingredientRepository.GetDefinitionNamesAsync(insufficientItems);

                throw new BusinessException(InventoryErrorCodes.BulkInsufficientStock)
                    .WithData("Ingredients", string.Join(", ", ingredientNames));
            }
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
        /// ise mutfağa gönderme reddedilir (aynı UOW içinde olduğundan FireLines işlemi de geri
        /// alınır); false (varsayılan) ise uyarı loglanıp bu satır için malzeme düşümü atlanır.
        /// </summary>
        private async Task HandleMissingRecipeAsync(Guid orderId, Guid productId)
        {
            var shouldReject = await _settingProvider.GetAsync<bool>(InventorySettings.RejectSaleWithoutRecipe);

            if (shouldReject)
            {
                throw new BusinessException(InventoryErrorCodes.ProductHasNoActiveRecipeForSale)
                    .WithData("OrderId", orderId)
                    .WithData("ProductId", productId);
            }

            _logger.LogWarning(
                "Order {OrderId}: product {ProductId} has no active recipe for this branch; stock was not consumed for this line.",
                orderId, productId);
        }
    }
}
