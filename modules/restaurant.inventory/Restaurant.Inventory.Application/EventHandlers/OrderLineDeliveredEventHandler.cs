using Restaurant.Inventory.Services;
using Restaurant.Order.Etos;
using System.Linq;
using System.Threading.Tasks;
using Volo.Abp.DependencyInjection;
using Volo.Abp.EventBus;

namespace Restaurant.Inventory.EventHandlers
{
    /// <summary>
    /// bkz. REST-200/201: mutfak gerektirmeyen (StockMode≠Recipe, ör. kola) bir sipariş satırı
    /// mutfak atlanarak doğrudan Teslim'e geçtiğinde (OrderLineDeliveredEto) tüketimi
    /// OrderLineStockConsumptionService'e devreder - OrderLineFiredEventHandler ile TAMAMEN AYNI
    /// tüketim mantığı (bkz. o servisin sınıf üstü dokümanı), yalnızca tetikleyen olay farklı.
    /// Aynı UOW içinde SENKRON çalışır (onUnitOfWorkComplete:false) - burada fırlatılan istisna,
    /// satırı teslim eden işlemi de geri alır.
    /// </summary>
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
                .Select(l => (l.OrderLineId, l.ProductVariantId, l.Quantity, l.SelectedModifierOptionIds))
                .ToList();

            return _consumptionService.ConsumeAsync(eventData.OrganizationUnitId, eventData.OrderNumber, lines);
        }
    }
}
