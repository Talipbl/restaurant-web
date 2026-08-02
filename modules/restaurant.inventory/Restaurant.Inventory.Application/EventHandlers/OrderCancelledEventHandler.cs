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
    /// Sipariş iptal edildiğinde (OrderCancelledEto) tetiklenir. Bu story'de yalnızca idempotent
    /// event işleme altyapısı kuruluyor (REST-103/132); daha önce düşülmüş malzemelerin "Return"
    /// tipinde stok hareketiyle geri alınması REST-137'nin kapsamında (hiç düşüm yapılmamış -
    /// kapanmadan iptal edilen - siparişte no-op olacak şekilde tasarlanacak).
    /// </summary>
    public class OrderCancelledEventHandler : ILocalEventHandler<OrderCancelledEto>, ITransientDependency
    {
        private readonly IRepository<ProcessedOrderEvent, Guid> _processedOrderEventRepository;
        private readonly IGuidGenerator _guidGenerator;

        public OrderCancelledEventHandler(
            IRepository<ProcessedOrderEvent, Guid> processedOrderEventRepository,
            IGuidGenerator guidGenerator)
        {
            _processedOrderEventRepository = processedOrderEventRepository;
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

            // TODO (REST-137): daha önce düşülen malzemeler varsa "Return" tipinde stok hareketiyle
            // geri alınacak; hiç düşüm yapılmamışsa no-op.

            var processedEvent = new ProcessedOrderEvent(
                _guidGenerator.Create(),
                eventData.OrderId,
                ProcessedOrderEventType.Cancelled,
                eventData.OrganizationUnitId);

            await _processedOrderEventRepository.InsertAsync(processedEvent, autoSave: true);
        }
    }
}
