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

        [HttpGet("{id}")]
        public async Task<GoodsReceiptDto> GetAsync(Guid id)
        {
            return await _goodsReceiptAppService.GetAsync(id);
        }

        [HttpGet]
        public async Task<PagedResultDto<GoodsReceiptDto>> GetListAsync([FromQuery] GetGoodsReceiptListDto input)
        {
            return await _goodsReceiptAppService.GetListAsync(input);
        }

        [HttpPost]
        public async Task<GoodsReceiptDto> CreateAsync([FromBody] CreateGoodsReceiptDto input)
        {
            return await _goodsReceiptAppService.CreateAsync(input);
        }
    }
}
