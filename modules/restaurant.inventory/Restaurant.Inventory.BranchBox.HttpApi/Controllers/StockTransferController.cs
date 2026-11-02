using Microsoft.AspNetCore.Mvc;
using Restaurant.Inventory.Dtos.StockTransferDtos;
using Restaurant.Inventory.Services;
using System;
using System.Threading.Tasks;
using Volo.Abp;
using Volo.Abp.Application.Dtos;
using Volo.Abp.AspNetCore.Mvc;

namespace Restaurant.Inventory.Controllers
{
    /// <summary>
    /// Stok transferi geçmişini ve kutudaki operasyonel create/send/receive/cancel akışlarını
    /// yayınlar. Yazmalar aynı transaction'da sync outbox'a kaydedilir.
    /// </summary>
    [Area(InventoryRemoteServiceConsts.ModuleName)]
    [RemoteService(Name = InventoryRemoteServiceConsts.RemoteServiceName)]
    [Route("api/inventory/stock-transfers")]
    public class StockTransferController : AbpControllerBase
    {
        private readonly IStockTransferAppService _stockTransferAppService;

        public StockTransferController(IStockTransferAppService stockTransferAppService)
        {
            _stockTransferAppService = stockTransferAppService;
        }

        /// <summary>
        /// Belirtilen kimliğe sahip stok transfer kaydını getirir.
        /// </summary>
        [HttpGet("{id}")]
        public async Task<StockTransferDto> GetAsync(Guid id)
        {
            return await _stockTransferAppService.GetAsync(id);
        }

        /// <summary>
        /// Filtreleme ve sayfalama kriterlerine göre stok transferleri listesini getirir.
        /// </summary>
        [HttpGet]
        public async Task<PagedResultDto<StockTransferDto>> GetListAsync([FromQuery] GetStockTransferListDto input)
        {
            return await _stockTransferAppService.GetListAsync(input);
        }

        [HttpPost]
        public Task<StockTransferDto> CreateAsync([FromBody] CreateStockTransferDto input) =>
            _stockTransferAppService.CreateAsync(input);

        [HttpPost("{id}/send")]
        public Task<StockTransferDto> SendAsync(Guid id) => _stockTransferAppService.SendAsync(id);

        [HttpPost("{id}/receive")]
        public Task<StockTransferDto> ReceiveAsync(Guid id, [FromBody] ReceiveStockTransferDto input) =>
            _stockTransferAppService.ReceiveAsync(id, input);

        [HttpPost("{id}/cancel")]
        public Task<StockTransferDto> CancelAsync(Guid id) => _stockTransferAppService.CancelAsync(id);
    }
}
