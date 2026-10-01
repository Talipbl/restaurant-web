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
    /// Üretim geçmişini, önizlemeyi ve REST-329 ile kutu otoritesine alınan üretim emri
    /// oluşturmayı yayınlar. Yazma aynı transaction'da sync outbox'a kaydedilir.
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

        [HttpPost("preview")]
        public Task<List<ProductionRequirementDto>> PreviewAsync([FromBody] PreviewProductionOrderDto input) =>
            _productionOrderAppService.PreviewAsync(input);

        [HttpPost]
        public Task<ProductionOrderDto> CreateAsync([FromBody] CreateProductionOrderDto input) =>
            _productionOrderAppService.CreateAsync(input);
    }
}
