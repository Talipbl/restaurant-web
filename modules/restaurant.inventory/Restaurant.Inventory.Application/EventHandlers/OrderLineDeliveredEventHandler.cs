using Restaurant.Inventory.Services;
using Restaurant.Order.Etos;
using System.Linq;
using System.Threading.Tasks;
using Volo.Abp.DependencyInjection;
using Volo.Abp.EventBus;

namespace Restaurant.Inventory.EventHandlers
{
    /// <summary>
    /// Mutfak gerektirmeyen doğrudan teslim edilebilir ürünler için stok tüketimi yapan event handler.
    /// </summary>
    [Restaurant.Shared.Sync.ReplayBehaviorAttribute(Restaurant.Shared.Sync.ReplayBehavior.Preserve)]
    public class OrderLineDeliveredEventHandler : ILocalEventHandler<OrderLineDeliveredEto>, ITransientDependency
    {
        private readonly OrderLineStockConsumptionService _consumptionService;

        public OrderLineDeliveredEventHandler(OrderLineStockConsumptionService consumptionService)
        {
            _consumptionService = consumptionService;
        }

        public Task HandleEventAsync(OrderLineDeliveredEto eventData)
        {
            var lines = eventData.Lines
                .Select(l => (l.OrderLineId, l.OrderLineKey, l.ProductVariantId, l.Quantity, l.SelectedModifierOptionIds))
                .ToList();

            return _consumptionService.ConsumeAsync(
                eventData.OrderId, eventData.OrganizationUnitId, eventData.OrderNumber, lines);
        }
    }
}
