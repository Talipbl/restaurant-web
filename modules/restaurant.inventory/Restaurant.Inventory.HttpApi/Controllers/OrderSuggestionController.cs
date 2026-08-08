using Microsoft.AspNetCore.Mvc;
using Restaurant.Inventory.Dtos.OrderSuggestionDtos;
using Restaurant.Inventory.Dtos.PurchaseOrderDtos;
using Restaurant.Inventory.Services;
using System.Collections.Generic;
using System.Threading.Tasks;
using Volo.Abp;
using Volo.Abp.AspNetCore.Mvc;

namespace Restaurant.Inventory.Controllers
{
    [Area(InventoryRemoteServiceConsts.ModuleName)]
    [RemoteService(Name = InventoryRemoteServiceConsts.RemoteServiceName)]
    [Route("api/inventory/order-suggestions")]
    public class OrderSuggestionController : AbpControllerBase
    {
        private readonly IOrderSuggestionAppService _orderSuggestionAppService;

        public OrderSuggestionController(IOrderSuggestionAppService orderSuggestionAppService)
        {
            _orderSuggestionAppService = orderSuggestionAppService;
        }

        [HttpGet]
        public async Task<List<OrderSuggestionDto>> GetListAsync()
        {
            return await _orderSuggestionAppService.GetListAsync();
        }

        [HttpPost("convert-to-purchase-orders")]
        public async Task<List<PurchaseOrderDto>> ConvertToPurchaseOrdersAsync([FromBody] ConvertOrderSuggestionsToPurchaseOrdersDto input)
        {
            return await _orderSuggestionAppService.ConvertToPurchaseOrdersAsync(input);
        }
    }
}
