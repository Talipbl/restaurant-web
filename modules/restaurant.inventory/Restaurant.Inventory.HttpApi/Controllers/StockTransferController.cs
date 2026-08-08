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

        [HttpGet("{id}")]
        public async Task<StockTransferDto> GetAsync(Guid id)
        {
            return await _stockTransferAppService.GetAsync(id);
        }

        [HttpGet]
        public async Task<PagedResultDto<StockTransferDto>> GetListAsync([FromQuery] GetStockTransferListDto input)
        {
            return await _stockTransferAppService.GetListAsync(input);
        }

        [HttpPost]
        public async Task<StockTransferDto> CreateAsync([FromBody] CreateStockTransferDto input)
        {
            return await _stockTransferAppService.CreateAsync(input);
        }

        [HttpPost("{id}/send")]
        public async Task<StockTransferDto> SendAsync(Guid id)
        {
            return await _stockTransferAppService.SendAsync(id);
        }

        [HttpPost("{id}/receive")]
        public async Task<StockTransferDto> ReceiveAsync(Guid id, [FromBody] ReceiveStockTransferDto input)
        {
            return await _stockTransferAppService.ReceiveAsync(id, input);
        }

        [HttpPost("{id}/cancel")]
        public async Task<StockTransferDto> CancelAsync(Guid id)
        {
            return await _stockTransferAppService.CancelAsync(id);
        }
    }
}
