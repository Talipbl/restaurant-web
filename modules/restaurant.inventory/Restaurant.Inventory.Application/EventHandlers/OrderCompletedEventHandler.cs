using Restaurant.Inventory.Entities;
using Restaurant.Order.Etos;
using System;
using System.Threading.Tasks;
using Volo.Abp.DependencyInjection;
using Volo.Abp.Domain.Repositories;
using Volo.Abp.EventBus;
using Volo.Abp.Guids;

namespace Restaurant.Inventory.EventHandlers
{
    /// <summary>
    /// Sipariş kapandığında (OrderCompletedEto) tetiklenir. Event bus altyapısı ve idempotency
    /// garantisi burada kuruluyor (REST-103/132); reçete bazlı gerçek malzeme tüketimi
    /// (RecipeManager.CalculateRequiredQuantities + InventoryManager.ConsumeStockBulkAsync)
    /// REST-104'ün kapsamında.
    /// </summary>
    public class OrderCompletedEventHandler : ILocalEventHandler<OrderCompletedEto>, ITransientDependency
    {
        private readonly IRepository<ProcessedOrderEvent, Guid> _processedOrderEventRepository;
        private readonly IGuidGenerator _guidGenerator;

        public OrderCompletedEventHandler(
            IRepository<ProcessedOrderEvent, Guid> processedOrderEventRepository,
            IGuidGenerator guidGenerator)
        {
            _processedOrderEventRepository = processedOrderEventRepository;
            _guidGenerator = guidGenerator;
        }

        public async Task HandleEventAsync(OrderCompletedEto eventData)
        {
            var alreadyProcessed = await _processedOrderEventRepository.AnyAsync(x =>
                x.OrderId == eventData.OrderId && x.EventType == ProcessedOrderEventType.Completed);

            if (alreadyProcessed)
            {
                return;
            }

            // TODO (REST-104): eventData.Lines'daki ürünlerin reçeteleri çözülüp
            // RecipeManager.CalculateRequiredQuantities + InventoryManager.ConsumeStockBulkAsync ile
            // gerçek stok düşümü burada yapılacak.

            var processedEvent = new ProcessedOrderEvent(
                _guidGenerator.Create(),
                eventData.OrderId,
                ProcessedOrderEventType.Completed,
                eventData.OrganizationUnitId);

            await _processedOrderEventRepository.InsertAsync(processedEvent, autoSave: true);
        }
    }
}
