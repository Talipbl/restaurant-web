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
    /// Üretim emri önizleme ve oluşturma — yalnız bulut host'unda yayınlanır (bkz. REST-325).
    /// Kutuda yayınlanan okuma yüzeyi <see cref="ProductionOrderController"/>'dadır.
    /// </summary>
    [Area(InventoryRemoteServiceConsts.ModuleName)]
    [RemoteService(Name = InventoryRemoteServiceConsts.RemoteServiceName)]
    [Route("api/inventory/production-orders")]
    public class ProductionOrderAdminController : AbpControllerBase
    {
        private readonly IProductionOrderAppService _productionOrderAppService;

        public ProductionOrderAdminController(IProductionOrderAppService productionOrderAppService)
        {
            _productionOrderAppService = productionOrderAppService;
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
