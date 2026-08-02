using System;
using System.Threading.Tasks;
using Restaurant.Order.DTOs;
using Volo.Abp.Application.Dtos;
using Volo.Abp.Application.Services;

namespace Restaurant.Order.Services
{
    public interface IOrderAppService : IApplicationService
    {
        Task<OrderDto> GetAsync(Guid id);

        Task<PagedResultDto<OrderDto>> GetListAsync(GetOrderListDto input);

        /// <summary>
        /// O anki (ambient) şubede yeni, boş bir sipariş açar; sipariş numarası otomatik üretilir.
        /// </summary>
        Task<OrderDto> CreateAsync(CreateOrderDto input);

        Task<OrderDto> AddLineAsync(Guid id, AddOrderLineDto input);

        Task<OrderDto> RemoveLineAsync(Guid id, int lineId);

        /// <summary>
        /// Siparişi kapatır (yalnızca tam ödenmiş siparişler kapatılabilir - bkz. Order.Close).
        /// Başarılı olursa OrderCompletedEto yayınlanır.
        /// </summary>
        Task<OrderDto> CloseAsync(Guid id);

        /// <summary>
        /// Siparişi iptal eder. Başarılı olursa OrderCancelledEto yayınlanır.
        /// </summary>
        Task<OrderDto> CancelAsync(Guid id);
    }
}
