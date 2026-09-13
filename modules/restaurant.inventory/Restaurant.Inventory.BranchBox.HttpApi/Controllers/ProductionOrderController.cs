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
    /// Üretim emirlerinin ve üretilebilir reçetelerin OKUNMASI — kutuya aktarılan geçmişin yerel ekranlarda görüntülenmesi
    /// için. Yazma fiilleri <c>ProductionOrderAdminController</c>'dadır ve yalnız bulut
    /// host'unda yayınlanır (bkz. REST-325).
    ///
    /// <para>
    /// Kutuda stok YAZMASI yoktur: bu uçların hiçbiri <c>[SyncCommand]</c> taşımıyor,
    /// yani şubede üretilen belge buluta hiç gitmez. Şubede fiilen gerçekleşen stok
    /// işlemlerinin kutuya taşınması REST-329'un konusudur.
    /// </para>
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
    }
}
