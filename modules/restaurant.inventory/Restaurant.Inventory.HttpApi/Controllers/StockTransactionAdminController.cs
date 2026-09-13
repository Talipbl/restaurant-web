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
    /// Stok hareketi kaydı oluşturma — yalnız bulut host'unda yayınlanır (bkz. REST-325).
    /// Kutuda yayınlanan okuma yüzeyi <see cref="StockTransactionController"/>'dadır.
    /// </summary>
    [Area(InventoryRemoteServiceConsts.ModuleName)]
    [RemoteService(Name = InventoryRemoteServiceConsts.RemoteServiceName)]
    [Route("api/inventory/stock-transactions")]
    [Authorize]
    public class StockTransactionAdminController : AbpControllerBase
    {
        private readonly IStockTransactionAppService _stockTransactionAppService;

        public StockTransactionAdminController(IStockTransactionAppService stockTransactionAppService)
        {
            _stockTransactionAppService = stockTransactionAppService;
        }

        /// <summary>
        /// Yeni bir stok hareketi kaydı oluşturur (satınalma, satış, düzeltme, zayi, iade vb.).
        /// </summary>
        [HttpPost]
        public async Task<List<StockTransactionDto>> CreateAsync(
            [FromBody] CreateStockTransactionDto input)
        {
            return await _stockTransactionAppService.CreateAsync(input);
        }
    }
}
