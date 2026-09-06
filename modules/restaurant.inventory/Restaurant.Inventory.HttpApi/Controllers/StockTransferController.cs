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
    /// Şubeler veya depolar arası stok transferlerinin (gönderim, kabul ve iptal) yönetimini sağlayan HTTP uç noktaları.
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

        /// <summary>
        /// Yeni bir şubeler arası stok transfer talebi oluşturur.
        /// </summary>
        [HttpPost]
        public async Task<StockTransferDto> CreateAsync([FromBody] CreateStockTransferDto input)
        {
            return await _stockTransferAppService.CreateAsync(input);
        }

        /// <summary>
        /// Stok transferini çıkış şubesinden sevk edildi olarak işaretler.
        /// </summary>
        [HttpPost("{id}/send")]
        public async Task<StockTransferDto> SendAsync(Guid id)
        {
            return await _stockTransferAppService.SendAsync(id);
        }

        /// <summary>
        /// Sevk edilen stok transferini hedef şubede teslim alır ve stok girişini yapar.
        /// </summary>
        [HttpPost("{id}/receive")]
        public async Task<StockTransferDto> ReceiveAsync(Guid id, [FromBody] ReceiveStockTransferDto input)
        {
            return await _stockTransferAppService.ReceiveAsync(id, input);
        }

        /// <summary>
        /// Stok transfer talebini iptal eder.
        /// </summary>
        [HttpPost("{id}/cancel")]
        public async Task<StockTransferDto> CancelAsync(Guid id)
        {
            return await _stockTransferAppService.CancelAsync(id);
        }
    }
}
