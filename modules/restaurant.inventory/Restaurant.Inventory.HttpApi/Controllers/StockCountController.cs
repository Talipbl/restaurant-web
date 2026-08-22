using Microsoft.AspNetCore.Mvc;
using Restaurant.Inventory.Dtos.StockCountDtos;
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
    [Route("api/inventory/stock-counts")]
    public class StockCountController : AbpControllerBase
    {
        private readonly IStockCountAppService _stockCountAppService;

        public StockCountController(IStockCountAppService stockCountAppService)
        {
            _stockCountAppService = stockCountAppService;
        }

        [HttpGet("{id}")]
        public async Task<StockCountDto> GetAsync(Guid id)
        {
            return await _stockCountAppService.GetAsync(id);
        }

        [HttpGet]
        public async Task<PagedResultDto<StockCountDto>> GetListAsync([FromQuery] GetStockCountListDto input)
        {
            return await _stockCountAppService.GetListAsync(input);
        }

        [HttpPost]
        public async Task<StockCountDto> CreateAsync([FromBody] CreateStockCountDto input)
        {
            return await _stockCountAppService.CreateAsync(input);
        }

        [HttpPost("{id}/start")]
        public async Task<StockCountDto> StartAsync(Guid id)
        {
            return await _stockCountAppService.StartAsync(id);
        }

        [HttpPut("{id}/lines/{ingredientId}")]
        public async Task<StockCountDto> SetLineActualQuantityAsync(Guid id, Guid ingredientId, [FromBody] SetStockCountLineActualQuantityDto input)
        {
            return await _stockCountAppService.SetLineActualQuantityAsync(id, ingredientId, input);
        }

        [HttpPost("{id}/approve")]
        public async Task<StockCountDto> ApproveAsync(Guid id)
        {
            return await _stockCountAppService.ApproveAsync(id);
        }

        [HttpPost("{id}/cancel")]
        public async Task<StockCountDto> CancelAsync(Guid id)
        {
            return await _stockCountAppService.CancelAsync(id);
        }
    }
}
