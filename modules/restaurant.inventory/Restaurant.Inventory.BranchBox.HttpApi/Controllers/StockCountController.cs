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
    /// <summary>
    /// Stok sayımı geçmişini ve REST-329 operasyonel sayım yaşam döngüsünü yayınlar.
    /// Yazmalar aynı transaction'da sync outbox'a kaydedilir.
    /// </summary>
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

        /// <summary>
        /// Belirtilen kimliğe sahip stok sayım kaydını getirir.
        /// </summary>
        [HttpGet("{id}")]
        public async Task<StockCountDto> GetAsync(Guid id)
        {
            return await _stockCountAppService.GetAsync(id);
        }

        /// <summary>
        /// Filtreleme ve sayfalama kriterlerine göre stok sayımları listesini getirir.
        /// </summary>
        [HttpGet]
        public async Task<PagedResultDto<StockCountDto>> GetListAsync([FromQuery] GetStockCountListDto input)
        {
            return await _stockCountAppService.GetListAsync(input);
        }

        [HttpPost]
        public Task<StockCountDto> CreateAsync([FromBody] CreateStockCountDto input) => _stockCountAppService.CreateAsync(input);

        [HttpPost("{id}/start")]
        public Task<StockCountDto> StartAsync(Guid id) => _stockCountAppService.StartAsync(id);

        [HttpPut("{id}/lines/{ingredientId}")]
        public Task<StockCountDto> SetLineActualQuantityAsync(Guid id, Guid ingredientId,
            [FromBody] SetStockCountLineActualQuantityDto input) =>
            _stockCountAppService.SetLineActualQuantityAsync(id, ingredientId, input);

        [HttpPost("{id}/approve")]
        public Task<StockCountDto> ApproveAsync(Guid id) => _stockCountAppService.ApproveAsync(id);

        [HttpPost("{id}/cancel")]
        public Task<StockCountDto> CancelAsync(Guid id) => _stockCountAppService.CancelAsync(id);
    }
}
