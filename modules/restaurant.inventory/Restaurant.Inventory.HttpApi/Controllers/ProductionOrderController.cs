using Microsoft.AspNetCore.Mvc;
using Restaurant.Inventory.Dtos.ProductionOrderDtos;
using Restaurant.Inventory.Services;
using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Volo.Abp;
using Volo.Abp.Application.Dtos;
using Volo.Abp.AspNetCore.Mvc;

namespace Restaurant.Inventory.Controllers
{
    [Area(InventoryRemoteServiceConsts.ModuleName)]
    [RemoteService(Name = InventoryRemoteServiceConsts.RemoteServiceName)]
    [Route("api/inventory/production-orders")]
    public class ProductionOrderController : AbpControllerBase
    {
        private readonly IProductionOrderAppService _productionOrderAppService;

        public ProductionOrderController(IProductionOrderAppService productionOrderAppService)
        {
            _productionOrderAppService = productionOrderAppService;
        }

        [HttpGet("{id}")]
        public async Task<ProductionOrderDto> GetAsync(Guid id)
        {
            return await _productionOrderAppService.GetAsync(id);
        }

        [HttpGet]
        public async Task<PagedResultDto<ProductionOrderDto>> GetListAsync([FromQuery] GetProductionOrderListDto input)
        {
            return await _productionOrderAppService.GetListAsync(input);
        }

        [HttpGet("producible-recipes")]
        public async Task<List<ProducibleRecipeDto>> GetProducibleRecipesAsync()
        {
            return await _productionOrderAppService.GetProducibleRecipesAsync();
        }

        [HttpPost("preview")]
        public async Task<List<ProductionRequirementDto>> PreviewAsync([FromBody] PreviewProductionOrderDto input)
        {
            return await _productionOrderAppService.PreviewAsync(input);
        }

        [HttpPost]
        public async Task<ProductionOrderDto> CreateAsync([FromBody] CreateProductionOrderDto input)
        {
            return await _productionOrderAppService.CreateAsync(input);
        }
    }
}
