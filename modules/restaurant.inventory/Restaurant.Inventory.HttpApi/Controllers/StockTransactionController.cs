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
    /// Stok hareketlerinin (giriş, çıkış, zayi, düzeltme vb.) listelenmesi ve kaydedilmesini sağlayan HTTP uç noktaları.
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
