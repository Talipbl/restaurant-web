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
    /// <summary>
    /// Otomatik sipariş önerileri ve satınalma siparişine dönüştürme işlemlerini yöneten HTTP uç noktaları.
    /// </summary>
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

        /// <summary>
        /// Aktif şube için oluşturulan otomatik sipariş önerileri listesini getirir.
        /// </summary>
        [HttpGet]
        public async Task<List<OrderSuggestionDto>> GetListAsync()
        {
            return await _orderSuggestionAppService.GetListAsync();
        }

        /// <summary>
        /// Seçilen sipariş önerilerini tedarikçi bazlı satınalma siparişlerine dönüştürür.
        /// </summary>
        [HttpPost("convert-to-purchase-orders")]
        public async Task<List<PurchaseOrderDto>> ConvertToPurchaseOrdersAsync([FromBody] ConvertOrderSuggestionsToPurchaseOrdersDto input)
        {
            return await _orderSuggestionAppService.ConvertToPurchaseOrdersAsync(input);
        }
    }
}
