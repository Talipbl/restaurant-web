using Microsoft.Extensions.Localization;
using Restaurant.Inventory.Entities;
using Restaurant.Inventory.Features;
using Restaurant.Inventory.Localization;
using Restaurant.Inventory.Services;
using Restaurant.Order;
using Restaurant.Order.Etos;
using System;
using System.Threading.Tasks;
using Volo.Abp.DependencyInjection;
using Volo.Abp.Domain.Repositories;
using Volo.Abp.EventBus;
using Volo.Abp.Features;

namespace Restaurant.Inventory.EventHandlers
{
    /// <summary>
    /// Bir sipariş satırı İkram veya Zayi olarak işaretlendiğinde (OrderLineVoidedEto) tetiklenir.
    /// </summary>
    [Restaurant.Shared.Sync.ReplayBehaviorAttribute(Restaurant.Shared.Sync.ReplayBehavior.Preserve)]
    public class OrderLineVoidedEventHandler : ILocalEventHandler<OrderLineVoidedEto>, ITransientDependency
    {
        private readonly IRepository<StockTransaction, Guid> _stockTransactionRepository;
        private readonly IRepository<Ingredient, Guid> _ingredientRepository;
        private readonly IRepository<IngredientDefinition, Guid> _ingredientDefinitionRepository;
        private readonly InventoryManager _inventoryManager;
        private readonly IStringLocalizer<InventoryResource> _localizer;
        private readonly IFeatureChecker _featureChecker;

        public OrderLineVoidedEventHandler(
            IRepository<StockTransaction, Guid> stockTransactionRepository,
            IRepository<Ingredient, Guid> ingredientRepository,
            IRepository<IngredientDefinition, Guid> ingredientDefinitionRepository,
            InventoryManager inventoryManager,
            IStringLocalizer<InventoryResource> localizer,
            IFeatureChecker featureChecker)
        {
            _stockTransactionRepository = stockTransactionRepository;
            _ingredientRepository = ingredientRepository;
            _ingredientDefinitionRepository = ingredientDefinitionRepository;
            _inventoryManager = inventoryManager;
            _localizer = localizer;
            _featureChecker = featureChecker;
        }

        /// <summary>Inventory kapalıysa telafi edilecek stok tüketimi yoktur; işlem sessizce atlanır.</summary>
        public async Task HandleEventAsync(OrderLineVoidedEto eventData)
        {
            if (eventData.Type != OrderLineStatus.Waste)
            {
                return;
            }

            if (!await _featureChecker.IsEnabledAsync(InventoryFeatures.GroupName))
            {
                return;
            }

            var consumedTransactions = await _stockTransactionRepository.GetListAsync(x =>
                x.OrderLineId == eventData.OrderLineId && x.Type == StockTransactionType.Sale);

            foreach (var transaction in consumedTransactions)
            {
                // Sale hareketleri negatif (çıkış) kaydedilir; geri eklenecek pozitif miktarı
                // elde etmek için toplamı negatife çeviriyoruz.
                var reversalQuantity = -transaction.Quantity;

                if (reversalQuantity <= 0)
                {
                    continue;
                }

                var ingredient = await _ingredientRepository.GetAsync(transaction.IngredientId);
                var definition = await _ingredientDefinitionRepository.GetAsync(ingredient.IngredientDefinitionId);
                var baseUnitCode = definition.BaseUnit.Code;

                await _inventoryManager.AddStockAsync(
                    transaction.IngredientId,
                    reversalQuantity,
                    baseUnitCode,
                    StockTransactionType.Sale,
                    unitCost: transaction.UnitCost,
                    referenceNumber: eventData.OrderNumber,
                    orderLineId: eventData.OrderLineId,
                    orderLineKey: eventData.OrderLineKey);

                await _inventoryManager.ConsumeStockAsync(
                    transaction.IngredientId,
                    reversalQuantity,
                    baseUnitCode,
                    StockTransactionType.Waste,
                    referenceNumber: eventData.OrderNumber,
                    notes: BuildWasteNote(eventData.WasteReason),
                    orderLineId: eventData.OrderLineId,
                    orderLineKey: eventData.OrderLineKey);
            }
        }

        private string? BuildWasteNote(WasteReason? wasteReason)
        {
            if (!wasteReason.HasValue)
            {
                return null;
            }

            var reasonText = _localizer[$"WasteReason:{(int)wasteReason.Value}"];
            return _localizer["Note:WasteReason", reasonText].Value;
        }
    }
}
