using Restaurant.Inventory.Services;
using Restaurant.Order.Etos;
using System.Linq;
using System.Threading.Tasks;
using Volo.Abp.DependencyInjection;
using Volo.Abp.EventBus;

namespace Restaurant.Inventory.EventHandlers
{
    /// <summary>
    /// Sipariş satırları mutfağa gönderildiğinde (OrderLineFiredEto) tüketimi
    /// OrderLineStockConsumptionService'e devreder (bkz. REST-104/135/192/200/201 - o servisin
    /// sınıf üstü dokümanı). Handler, yayınlandığı unit of work ile aynı UOW içinde SENKRON çalışır
    /// (onUnitOfWorkComplete:false, bkz. REST-103) - burada fırlatılan istisna, satırları mutfağa
    /// gönderen işlemi de geri alır. Yeniden teslimat (redelivery) söz konusu olmadığından (senkron
    /// çağrı, event bus kuyruğu yok) ayrı bir idempotency tablosuna gerek yoktur - Order tarafındaki
    /// geçiş kontrolü (yalnızca New -> InKitchen) zaten aynı satırın iki kez ateşlenmesini engeller.
    /// </summary>
    public class OrderLineFiredEventHandler : ILocalEventHandler<OrderLineFiredEto>, ITransientDependency
    {
        private readonly OrderLineStockConsumptionService _consumptionService;

        public OrderLineFiredEventHandler(OrderLineStockConsumptionService consumptionService)
        {
            _consumptionService = consumptionService;
        }

        public Task HandleEventAsync(OrderLineFiredEto eventData)
        {
            var lines = eventData.Lines
                .Select(l => (l.OrderLineId, l.ProductVariantId, l.Quantity, l.SelectedModifierOptionIds))
                .ToList();

            return _consumptionService.ConsumeAsync(eventData.OrganizationUnitId, eventData.OrderNumber, lines);
        }
    }
}
