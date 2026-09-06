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
    /// <summary>
    /// Yarı mamul ve reçete üretim emirlerini (üretim/hazırlık) yöneten HTTP uç noktaları.
    /// </summary>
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

        /// <summary>
        /// Belirtilen kimliğe sahip üretim emrinin detaylarını getirir.
        /// </summary>
        [HttpGet("{id}")]
        public async Task<ProductionOrderDto> GetAsync(Guid id)
        {
            return await _productionOrderAppService.GetAsync(id);
        }

        /// <summary>
        /// Filtreleme ve sayfalama kriterlerine göre üretim emirleri listesini getirir.
        /// </summary>
        [HttpGet]
        public async Task<PagedResultDto<ProductionOrderDto>> GetListAsync([FromQuery] GetProductionOrderListDto input)
        {
            return await _productionOrderAppService.GetListAsync(input);
        }

        /// <summary>
        /// Üretilebilir reçetelerin ve yarı mamullerin listesini getirir.
        /// </summary>
        [HttpGet("producible-recipes")]
        public async Task<List<ProducibleRecipeDto>> GetProducibleRecipesAsync()
        {
            return await _productionOrderAppService.GetProducibleRecipesAsync();
        }

        /// <summary>
        /// Üretim emri öncesinde gereken hammadde ve stok yeterlilik önizlemesini getirir.
        /// </summary>
        [HttpPost("preview")]
        public async Task<List<ProductionRequirementDto>> PreviewAsync([FromBody] PreviewProductionOrderDto input)
        {
            return await _productionOrderAppService.PreviewAsync(input);
        }

        /// <summary>
        /// Yeni bir üretim emri oluşturur ve hammadde düşümü ile mamul girişini gerçekleştirir.
        /// </summary>
        [HttpPost]
        public async Task<ProductionOrderDto> CreateAsync([FromBody] CreateProductionOrderDto input)
        {
            return await _productionOrderAppService.CreateAsync(input);
        }
    }
}
