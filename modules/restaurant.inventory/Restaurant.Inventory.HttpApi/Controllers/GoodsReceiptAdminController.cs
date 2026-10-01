using Microsoft.AspNetCore.Mvc;
using Restaurant.Inventory.Dtos.GoodsReceiptDtos;
using Restaurant.Inventory.Services;
using System;
using System.Threading.Tasks;
using Volo.Abp;
using Volo.Abp.Application.Dtos;
using Volo.Abp.AspNetCore.Mvc;

namespace Restaurant.Inventory.Controllers
{
    /// <summary>
    /// Mal kabul oluşturma — yalnız bulut host'unda yayınlanır (bkz. REST-325).
    /// Kutuda yayınlanan okuma yüzeyi <see cref="GoodsReceiptController"/>'dadır.
    /// </summary>
    [Area(InventoryRemoteServiceConsts.ModuleName)]
    [RemoteService(Name = InventoryRemoteServiceConsts.RemoteServiceName)]
    [Route("api/inventory/goods-receipts")]
    public class GoodsReceiptAdminController : AbpControllerBase
    {
        private readonly IGoodsReceiptAppService _goodsReceiptAppService;

        public GoodsReceiptAdminController(IGoodsReceiptAppService goodsReceiptAppService)
        {
            _goodsReceiptAppService = goodsReceiptAppService;
        }

        /// <summary>
        /// Yeni bir mal kabul kaydı oluşturur ve ilgili stok girişlerini gerçekleştirir.
        /// </summary>
        [HttpPost]
        public async Task<GoodsReceiptDto> CreateAsync([FromBody] CreateGoodsReceiptDto input)
        {
            return await _goodsReceiptAppService.CreateAsync(input);
        }
    }
}
