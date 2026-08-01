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
        Task<OrderDto> CreateAsync();

        Task<OrderDto> AddLineAsync(Guid id, AddOrderLineDto input);

        Task<OrderDto> RemoveLineAsync(Guid id, int lineId);
    }
}
