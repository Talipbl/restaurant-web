using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Restaurant.Inventory.Dtos.StockTransactionDtos;
using Restaurant.Inventory.Services;
using System.Collections.Generic;
using System.Threading.Tasks;
using Volo.Abp;
using Volo.Abp.Application.Dtos;
using Volo.Abp.AspNetCore.Mvc;

namespace Restaurant.Inventory.Controllers
{
    /// <summary>
    /// Stok hareketi geçmişini ve REST-329 ile kutu otoritesine alınan manuel hareketi yayınlar.
    /// Yazma aynı transaction'da sync outbox'a kaydedilir.
    /// </summary>
    [Area(InventoryRemoteServiceConsts.ModuleName)]
    [RemoteService(Name = InventoryRemoteServiceConsts.RemoteServiceName)]
    [Route("api/inventory/stock-transactions")]
    [Authorize]
    public class StockTransactionController : AbpControllerBase
    {
        private readonly IStockTransactionAppService _stockTransactionAppService;

        public StockTransactionController(IStockTransactionAppService stockTransactionAppService)
        {
            _stockTransactionAppService = stockTransactionAppService;
        }

        /// <summary>
        /// Filtreleme ve sayfalama kriterlerine göre stok hareketleri listesini getirir.
        /// </summary>
        [HttpGet]
        public async Task<PagedResultDto<StockTransactionDto>> GetListAsync(
            [FromQuery] GetStockTransactionListDto input)
        {
            return await _stockTransactionAppService.GetListAsync(input);
        }

        [HttpPost]
        public Task<List<StockTransactionDto>> CreateAsync([FromBody] CreateStockTransactionDto input) =>
            _stockTransactionAppService.CreateAsync(input);
    }
}
