using Microsoft.AspNetCore.Mvc;
using Restaurant.Order.DTOs;
using Restaurant.Order.Services;
using System;
using System.Threading.Tasks;
using Volo.Abp;
using Volo.Abp.Application.Dtos;
using Volo.Abp.AspNetCore.Mvc;

namespace Restaurant.Order.Controllers
{
    [Area(OrderRemoteServiceConsts.ModuleName)]
    [RemoteService(Name = OrderRemoteServiceConsts.RemoteServiceName)]
    [Route("api/order/orders")]
    public class OrderController : AbpControllerBase
    {
        private readonly IOrderAppService _orderAppService;

        public OrderController(IOrderAppService orderAppService)
        {
            _orderAppService = orderAppService;
        }

        /// <summary>
        /// Get order by ID
        /// </summary>
        [HttpGet("{id}")]
        public async Task<OrderDto> GetAsync(Guid id)
        {
            return await _orderAppService.GetAsync(id);
        }

        /// <summary>
        /// Get order list with filtering and paging
        /// </summary>
        [HttpGet]
        public async Task<PagedResultDto<OrderDto>> GetListAsync([FromQuery] GetOrderListDto input)
        {
            return await _orderAppService.GetListAsync(input);
        }

        /// <summary>
        /// Open a new order in the current (ambient) branch
        /// </summary>
        [HttpPost]
        public async Task<OrderDto> CreateAsync([FromBody] CreateOrderDto input)
        {
            return await _orderAppService.CreateAsync(input);
        }

        /// <summary>
        /// Add a line to an order
        /// </summary>
        [HttpPost("{id}/lines")]
        public async Task<OrderDto> AddLineAsync(Guid id, [FromBody] AddOrderLineDto input)
        {
            return await _orderAppService.AddLineAsync(id, input);
        }

        /// <summary>
        /// Remove a line from an order
        /// </summary>
        [HttpDelete("{id}/lines/{lineId}")]
        public async Task<OrderDto> RemoveLineAsync(Guid id, int lineId)
        {
            return await _orderAppService.RemoveLineAsync(id, lineId);
        }

        /// <summary>
        /// Close an order
        /// </summary>
        [HttpPost("{id}/close")]
        public async Task<OrderDto> CloseAsync(Guid id)
        {
            return await _orderAppService.CloseAsync(id);
        }

        /// <summary>
        /// Cancel an order
        /// </summary>
        [HttpPost("{id}/cancel")]
        public async Task<OrderDto> CancelAsync(Guid id)
        {
            return await _orderAppService.CancelAsync(id);
        }
    }
}
