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
    /// Mal kabul (irsaliye/fatura girişi) işlemlerini yöneten HTTP uç noktaları.
    /// </summary>
    [Area(InventoryRemoteServiceConsts.ModuleName)]
    [RemoteService(Name = InventoryRemoteServiceConsts.RemoteServiceName)]
    [Route("api/inventory/goods-receipts")]
    public class GoodsReceiptController : AbpControllerBase
    {
        private readonly IGoodsReceiptAppService _goodsReceiptAppService;

        public GoodsReceiptController(IGoodsReceiptAppService goodsReceiptAppService)
        {
            _goodsReceiptAppService = goodsReceiptAppService;
        }

        /// <summary>
        /// Belirtilen kimliğe sahip mal kabul kaydını getirir.
        /// </summary>
        [HttpGet("{id}")]
        public async Task<GoodsReceiptDto> GetAsync(Guid id)
        {
            return await _goodsReceiptAppService.GetAsync(id);
        }

        /// <summary>
        /// Filtreleme ve sayfalama kriterlerine göre mal kabul kayıtları listesini getirir.
        /// </summary>
        [HttpGet]
        public async Task<PagedResultDto<GoodsReceiptDto>> GetListAsync([FromQuery] GetGoodsReceiptListDto input)
        {
            return await _goodsReceiptAppService.GetListAsync(input);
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
