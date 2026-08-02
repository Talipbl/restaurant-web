using Microsoft.Extensions.Logging;
using Restaurant.Inventory.Entities;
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
using Volo.Abp.Guids;
using Volo.Abp.Settings;

namespace Restaurant.Inventory.EventHandlers
{
    /// <summary>
    /// Sipariş kapandığında (OrderCompletedEto) satırlardaki ürünlerin reçeteleri çözülüp gerekli
    /// malzeme miktarı hesaplanır ve şubenin stoğundan atomik olarak düşülür (REST-104). Handler,
    /// yayınlandığı unit of work ile aynı UOW içinde çalışır (bkz. REST-103/131) - bu yüzden burada
    /// fırlatılan herhangi bir istisna, siparişi kapatan işlemi de geri alır (BusinessException
    /// fırlatan "reddet" politikaları bu sayede sipariş kapatmayı da iptal eder).
    /// </summary>
    public class OrderCompletedEventHandler : ILocalEventHandler<OrderCompletedEto>, ITransientDependency
    {
        private readonly IRepository<ProcessedOrderEvent, Guid> _processedOrderEventRepository;
        private readonly IRepository<Recipe, Guid> _recipeRepository;
        private readonly RecipeManager _recipeManager;
        private readonly InventoryManager _inventoryManager;
        private readonly ISettingProvider _settingProvider;
        private readonly IGuidGenerator _guidGenerator;
        private readonly ILogger<OrderCompletedEventHandler> _logger;

        public OrderCompletedEventHandler(
            IRepository<ProcessedOrderEvent, Guid> processedOrderEventRepository,
            IRepository<Recipe, Guid> recipeRepository,
            RecipeManager recipeManager,
            InventoryManager inventoryManager,
            ISettingProvider settingProvider,
            IGuidGenerator guidGenerator,
            ILogger<OrderCompletedEventHandler> logger)
        {
            _processedOrderEventRepository = processedOrderEventRepository;
            _recipeRepository = recipeRepository;
            _recipeManager = recipeManager;
            _inventoryManager = inventoryManager;
            _settingProvider = settingProvider;
            _guidGenerator = guidGenerator;
            _logger = logger;
        }

        public async Task HandleEventAsync(OrderCompletedEto eventData)
        {
            var alreadyProcessed = await _processedOrderEventRepository.AnyAsync(x =>
                x.OrderId == eventData.OrderId && x.EventType == ProcessedOrderEventType.Completed);

            if (alreadyProcessed)
            {
                return;
            }

            var requirements = await CalculateIngredientRequirementsAsync(eventData);

            if (requirements.Count > 0)
            {
                await _inventoryManager.ConsumeStockBulkAsync(
                    requirements,
                    StockTransactionType.Sale,
                    eventData.OrderNumber);
            }

            var processedEvent = new ProcessedOrderEvent(
                _guidGenerator.Create(),
                eventData.OrderId,
                ProcessedOrderEventType.Completed,
                eventData.OrganizationUnitId);

            await _processedOrderEventRepository.InsertAsync(processedEvent, autoSave: true);
        }

        /// <summary>
        /// Satırlardaki her ürün için geçerli reçeteyi bulur, RecipeManager ile malzeme
        /// ihtiyacını (IngredientDefinitionId bazında) hesaplar ve birden fazla satırda/üründe
        /// aynı malzeme çıkarsa toplar; en sonda her IngredientDefinitionId, şubenin (branch)
        /// somut stok kaydına (Ingredient.Id) çözümlenir - bkz. GetOrCreateIngredientAsync.
        /// </summary>
        private async Task<Dictionary<Guid, (decimal Quantity, string UnitCode)>> CalculateIngredientRequirementsAsync(
            OrderCompletedEto eventData)
        {
            var definitionRequirements = new Dictionary<Guid, (decimal Quantity, string UnitCode)>();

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

                foreach (var (definitionId, quantity) in quantities)
                {
                    var unitCode = unitCodes[definitionId];

                    definitionRequirements[definitionId] = definitionRequirements.TryGetValue(definitionId, out var existing)
                        ? (existing.Quantity + quantity, unitCode)
                        : (quantity, unitCode);
                }
            }

            var requirements = new Dictionary<Guid, (decimal Quantity, string UnitCode)>();

            foreach (var (definitionId, requirement) in definitionRequirements)
            {
                var ingredient = await _inventoryManager.GetOrCreateIngredientAsync(
                    definitionId, eventData.OrganizationUnitId);

                requirements[ingredient.Id] = requirement;
            }

            return requirements;
        }

        /// <summary>
        /// Reçete şubeye özelse önce o, yoksa tenant geneli reçete geçerli olur (bkz. REST-134,
        /// Recipe.IsAvailableIn/IsTenantWide). RecipeAppService.ValidateRecipeScopeAsync aynı ürün
        /// için aynı kapsamda birden fazla aktif reçete oluşmasını zaten engelliyor; burada yine de
        /// savunmacı olarak FirstOrDefault kullanılıyor.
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
        /// ise satış reddedilir (exception fırlatılır - aynı UOW içinde olduğundan sipariş kapatma
        /// işlemi de geri alınır); false (varsayılan) ise uyarı loglanıp bu satır için malzeme
        /// düşümü atlanıp diğer satırlarla devam edilir.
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
