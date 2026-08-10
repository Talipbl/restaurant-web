using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Restaurant.Inventory.Services;
using System.Collections.Generic;
using System.Threading.Tasks;
using Volo.Abp;
using Volo.Abp.Application.Dtos;
using Volo.Abp.AspNetCore.Mvc;

namespace Restaurant.Inventory.Dtos
{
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
        /// Get stock transaction list with filtering and paging
        /// </summary>
        [HttpGet]
        public async Task<PagedResultDto<StockTransactionDto>> GetListAsync(
            [FromQuery] GetStockTransactionListDto input)
        {
            return await _stockTransactionAppService.GetListAsync(input);
        }

        /// <summary>
        /// Create a new stock transaction (purchase, sale, adjustment, waste, return)
        /// </summary>
        [HttpPost]
        public async Task<List<StockTransactionDto>> CreateAsync(
            [FromBody] CreateStockTransactionDto input)
        {
            return await _stockTransactionAppService.CreateAsync(input);
        }
    }
}
