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
    /// Stok transferi oluşturma, sevk, kabul ve iptal — yalnız bulut host'unda yayınlanır (bkz. REST-325).
    /// Kutuda yayınlanan okuma yüzeyi <see cref="StockTransferController"/>'dadır.
    /// </summary>
    [Area(InventoryRemoteServiceConsts.ModuleName)]
    [RemoteService(Name = InventoryRemoteServiceConsts.RemoteServiceName)]
    [Route("api/inventory/stock-transfers")]
    public class StockTransferAdminController : AbpControllerBase
    {
        private readonly IStockTransferAppService _stockTransferAppService;

        public StockTransferAdminController(IStockTransferAppService stockTransferAppService)
        {
            _stockTransferAppService = stockTransferAppService;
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
