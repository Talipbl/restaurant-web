using Microsoft.Extensions.Logging;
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
        private readonly ILogger<OrderLineFiredEventHandler> _logger;

        public OrderLineFiredEventHandler(
            IRepository<Recipe, Guid> recipeRepository,
            IIngredientRepository ingredientRepository,
            RecipeManager recipeManager,
            InventoryManager inventoryManager,
            ISettingProvider settingProvider,
            ILogger<OrderLineFiredEventHandler> logger)
        {
            _recipeRepository = recipeRepository;
            _ingredientRepository = ingredientRepository;
            _recipeManager = recipeManager;
            _inventoryManager = inventoryManager;
            _settingProvider = settingProvider;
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
                        notes: $"Fired - order {eventData.OrderNumber}, line {orderLineId}",
                        orderLineId: orderLineId);
                }
            }
        }

        /// <summary>
        /// Satırlardaki her ürün için geçerli reçeteyi bulur, RecipeManager ile malzeme ihtiyacını
        /// (somut Ingredient.Id bazında) hesaplar. Satır bazlı (lineRequirements) VE toplam
        /// (combinedRequirements, ön kontrol için) olmak üzere iki görünüm döner.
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

                var quantities = _recipeManager.CalculateRequiredQuantities(recipe, line.Quantity);
                var unitCodes = _recipeManager.GetRequiredIngredients(recipe);

                var perLine = new Dictionary<Guid, (decimal Quantity, string UnitCode)>();

                foreach (var (definitionId, quantity) in quantities)
                {
                    var unitCode = unitCodes[definitionId];
                    var ingredient = await _inventoryManager.GetOrCreateIngredientAsync(
                        definitionId, eventData.OrganizationUnitId);

                    perLine[ingredient.Id] = (quantity, unitCode);

                    combinedRequirements[ingredient.Id] = combinedRequirements.TryGetValue(ingredient.Id, out var existing)
                        ? (existing.Quantity + quantity, unitCode)
                        : (quantity, unitCode);
                }

                lineRequirements[line.OrderLineId] = perLine;
            }

            return (lineRequirements, combinedRequirements);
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
                r => r.ProductId == productId && r.IsActive,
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
