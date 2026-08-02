using Restaurant.Inventory.Entities;
using Restaurant.Inventory.Services;
using Restaurant.Order.Etos;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Volo.Abp.DependencyInjection;
using Volo.Abp.Domain.Repositories;
using Volo.Abp.EventBus;
using Volo.Abp.Guids;

namespace Restaurant.Inventory.EventHandlers
{
    /// <summary>
    /// Sipariş iptal edildiğinde (OrderCancelledEto) tetiklenir. Daha önce bu sipariş için
    /// (ReferenceNumber = OrderNumber) düşülmüş "Sale" tipindeki stok hareketleri varsa, aynı
    /// miktarlar "Return" tipinde geri eklenir (bkz. REST-137). Hiç düşüm yapılmamışsa (ör. sipariş
    /// hiç kapanmadan iptal edildiyse) sorgu boş döner ve doğal olarak no-op olunur.
    /// NOT: Mevcut Order durum makinesinde Closed -> Cancelled geçişi tanımlı değil (bkz.
    /// Order.AllowedTransitions), yani OrderCompletedEto'dan SONRA aynı sipariş için
    /// OrderCancelledEto asla yayınlanamaz - bu handler bugün için pratikte hep no-op çalışır,
    /// ancak sözleşme/iş kuralı ileride gevşetilirse (ör. kapalı siparişin yeniden açılıp iptal
    /// edilmesi) doğru davranacak şekilde savunmacı olarak yazıldı.
    /// </summary>
    public class OrderCancelledEventHandler : ILocalEventHandler<OrderCancelledEto>, ITransientDependency
    {
        private readonly IRepository<ProcessedOrderEvent, Guid> _processedOrderEventRepository;
        private readonly IRepository<StockTransaction, Guid> _stockTransactionRepository;
        private readonly IRepository<Ingredient, Guid> _ingredientRepository;
        private readonly IRepository<IngredientDefinition, Guid> _ingredientDefinitionRepository;
        private readonly InventoryManager _inventoryManager;
        private readonly IGuidGenerator _guidGenerator;

        public OrderCancelledEventHandler(
            IRepository<ProcessedOrderEvent, Guid> processedOrderEventRepository,
            IRepository<StockTransaction, Guid> stockTransactionRepository,
            IRepository<Ingredient, Guid> ingredientRepository,
            IRepository<IngredientDefinition, Guid> ingredientDefinitionRepository,
            InventoryManager inventoryManager,
            IGuidGenerator guidGenerator)
        {
            _processedOrderEventRepository = processedOrderEventRepository;
            _stockTransactionRepository = stockTransactionRepository;
            _ingredientRepository = ingredientRepository;
            _ingredientDefinitionRepository = ingredientDefinitionRepository;
            _inventoryManager = inventoryManager;
            _guidGenerator = guidGenerator;
        }

        public async Task HandleEventAsync(OrderCancelledEto eventData)
        {
            var alreadyProcessed = await _processedOrderEventRepository.AnyAsync(x =>
                x.OrderId == eventData.OrderId && x.EventType == ProcessedOrderEventType.Cancelled);

            if (alreadyProcessed)
            {
                return;
            }

            await ReturnPreviouslyConsumedStockAsync(eventData);

            var processedEvent = new ProcessedOrderEvent(
                _guidGenerator.Create(),
                eventData.OrderId,
                ProcessedOrderEventType.Cancelled,
                eventData.OrganizationUnitId);

            await _processedOrderEventRepository.InsertAsync(processedEvent, autoSave: true);
        }

        private async Task ReturnPreviouslyConsumedStockAsync(OrderCancelledEto eventData)
        {
            var consumedTransactions = await _stockTransactionRepository.GetListAsync(x =>
                x.ReferenceNumber == eventData.OrderNumber && x.Type == StockTransactionType.Sale);

            if (consumedTransactions.Count == 0)
            {
                return;
            }

            // Sale hareketleri negatif (çıkış) kaydedilir - geri iade edilecek pozitif miktarı
            // elde etmek için toplamı negatife çeviriyoruz.
            var consumedByIngredient = consumedTransactions
                .GroupBy(x => x.IngredientId)
                .ToDictionary(g => g.Key, g => -g.Sum(x => x.Quantity));

            foreach (var (ingredientId, quantity) in consumedByIngredient)
            {
                if (quantity <= 0)
                {
                    continue;
                }

                var ingredient = await _ingredientRepository.GetAsync(ingredientId);
                var definition = await _ingredientDefinitionRepository.GetAsync(ingredient.IngredientDefinitionId);

                await _inventoryManager.AddStockAsync(
                    ingredientId,
                    quantity,
                    definition.BaseUnit.Code,
                    StockTransactionType.Return,
                    referenceNumber: eventData.OrderNumber);
            }
        }
    }
}
