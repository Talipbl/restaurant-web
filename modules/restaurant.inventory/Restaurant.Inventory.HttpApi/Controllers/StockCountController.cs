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
    /// Dönemsel ve anlık fiziksel stok sayımı, sayım farkı tespiti ve onaylama işlemlerini yöneten HTTP uç noktaları.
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

        /// <summary>
        /// Yeni bir stok sayımı başlatma kaydı oluşturur.
        /// </summary>
        [HttpPost]
        public async Task<StockCountDto> CreateAsync([FromBody] CreateStockCountDto input)
        {
            return await _stockCountAppService.CreateAsync(input);
        }

        /// <summary>
        /// Stok sayım sürecini fiilen başlatır ve mevcut teorik stokları dondurur.
        /// </summary>
        [HttpPost("{id}/start")]
        public async Task<StockCountDto> StartAsync(Guid id)
        {
            return await _stockCountAppService.StartAsync(id);
        }

        /// <summary>
        /// Sayım satırındaki malzemenin fiili sayım miktarını günceller.
        /// </summary>
        [HttpPut("{id}/lines/{ingredientId}")]
        public async Task<StockCountDto> SetLineActualQuantityAsync(Guid id, Guid ingredientId, [FromBody] SetStockCountLineActualQuantityDto input)
        {
            return await _stockCountAppService.SetLineActualQuantityAsync(id, ingredientId, input);
        }

        /// <summary>
        /// Stok sayımını onaylar ve oluşan farklar için düzeltme stok hareketlerini kaydeder.
        /// </summary>
        [HttpPost("{id}/approve")]
        public async Task<StockCountDto> ApproveAsync(Guid id)
        {
            return await _stockCountAppService.ApproveAsync(id);
        }

        /// <summary>
        /// Stok sayım işlemini iptal eder.
        /// </summary>
        [HttpPost("{id}/cancel")]
        public async Task<StockCountDto> CancelAsync(Guid id)
        {
            return await _stockCountAppService.CancelAsync(id);
        }
    }
}
