using Microsoft.AspNetCore.Mvc;
using Restaurant.Order.Dtos;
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
        private readonly IOrderReportAppService _orderReportAppService;

        public OrderController(IOrderAppService orderAppService, IOrderReportAppService orderReportAppService)
        {
            _orderAppService = orderAppService;
            _orderReportAppService = orderReportAppService;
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

        /// <summary>Change service type and table assignment for an open order.</summary>
        [HttpPut("{id}/service-context")]
        public async Task<OrderDto> UpdateServiceContextAsync(Guid id, [FromBody] UpdateOrderServiceContextDto input)
        {
            return await _orderAppService.UpdateServiceContextAsync(id, input);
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
        public async Task<OrderDto> CancelAsync(Guid id, [FromBody] CancelOrderDto input)
        {
            return await _orderAppService.CancelAsync(id, input);
        }

        /// <summary>
        /// Fire selected lines to the kitchen
        /// </summary>
        [HttpPost("{id}/lines/fire")]
        public async Task<OrderDto> FireLinesAsync(Guid id, [FromBody] OrderLineIdsDto input)
        {
            return await _orderAppService.FireLinesAsync(id, input);
        }

        /// <summary>
        /// Mark selected lines as ready
        /// </summary>
        [HttpPost("{id}/lines/ready")]
        public async Task<OrderDto> MarkLinesReadyAsync(Guid id, [FromBody] OrderLineIdsDto input)
        {
            return await _orderAppService.MarkLinesReadyAsync(id, input);
        }

        /// <summary>
        /// Mark selected lines as delivered
        /// </summary>
        [HttpPost("{id}/lines/delivered")]
        public async Task<OrderDto> MarkLinesDeliveredAsync(Guid id, [FromBody] OrderLineIdsDto input)
        {
            return await _orderAppService.MarkLinesDeliveredAsync(id, input);
        }

        /// <summary>
        /// Deliver selected lines directly, skipping the kitchen (StockMode≠Recipe products only - bkz. REST-200/201)
        /// </summary>
        [HttpPost("{id}/lines/deliver-directly")]
        public async Task<OrderDto> DeliverLinesDirectlyAsync(Guid id, [FromBody] OrderLineIdsDto input)
        {
            return await _orderAppService.DeliverLinesDirectlyAsync(id, input);
        }

        /// <summary>
        /// Void a line that has not been fired yet
        /// </summary>
        [HttpPost("{id}/lines/{lineId}/void")]
        public async Task<OrderDto> VoidLineAsync(Guid id, int lineId)
        {
            return await _orderAppService.VoidLineAsync(id, lineId);
        }

        /// <summary>
        /// Mark a fired line as complimentary
        /// </summary>
        [HttpPost("{id}/lines/{lineId}/comp")]
        public async Task<OrderDto> CompLineAsync(Guid id, int lineId)
        {
            return await _orderAppService.CompLineAsync(id, lineId);
        }

        /// <summary>
        /// Mark a fired line as waste
        /// </summary>
        [HttpPost("{id}/lines/{lineId}/waste")]
        public async Task<OrderDto> WasteLineAsync(Guid id, int lineId, [FromBody] WasteOrderLineDto input)
        {
            return await _orderAppService.WasteLineAsync(id, lineId, input);
        }

        /// <summary>
        /// Add a payment to an order
        /// </summary>
        [HttpPost("{id}/payments")]
        public async Task<OrderDto> AddPaymentAsync(Guid id, [FromBody] AddPaymentDto input)
        {
            return await _orderAppService.AddPaymentAsync(id, input);
        }

        /// <summary>
        /// Apply a discount to the order total (distributed pro-rata across lines - bkz. REST-204)
        /// </summary>
        [HttpPost("{id}/discount")]
        public async Task<OrderDto> ApplyDiscountAsync(Guid id, [FromBody] ApplyDiscountDto input)
        {
            return await _orderAppService.ApplyDiscountAsync(id, input);
        }

        /// <summary>
        /// bkz. REST-185 - indirimin kâr marjına etkisini (net fiyat üzerinden) raporlar.
        /// </summary>
        [HttpGet("discount-margin-report")]
        public async Task<DiscountMarginReportDto> GetDiscountMarginReportAsync(
            [FromQuery] DateTime fromDate, [FromQuery] DateTime toDate, [FromQuery] Guid? organizationUnitId = null)
        {
            return await _orderReportAppService.GetDiscountMarginReportAsync(fromDate, toDate, organizationUnitId);
        }
    }
}
