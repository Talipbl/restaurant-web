using Microsoft.AspNetCore.Mvc;
using Restaurant.Inventory.Dtos.IngredientDtos;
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
    /// Hammadde tanımlarının, birim dönüşümlerinin ve stok durumlarının OKUNMASI — kutuya aktarılan geçmişin yerel ekranlarda görüntülenmesi
    /// için. Yazma fiilleri <c>IngredientAdminController</c>'dadır ve yalnız bulut
    /// host'unda yayınlanır (bkz. REST-325).
    ///
    /// <para>
    /// Hammadde tanımı bulut otoritesindedir ve kutuya başlangıç paketiyle iner;
    /// kutuda değiştirilseydi buluta hiç gitmez, üstelik reçete tüketim hesabını
    /// iki tarafta farklılaştırırdı.
    /// </para>
    /// </summary>
    [Area(InventoryRemoteServiceConsts.ModuleName)]
    [RemoteService(Name = InventoryRemoteServiceConsts.RemoteServiceName)]
    [Route("api/inventory/ingredients")]
    public class IngredientController : AbpControllerBase
    {
        private readonly IIngredientAppService _ingredientAppService;

        public IngredientController(IIngredientAppService ingredientAppService)
        {
            _ingredientAppService = ingredientAppService;
        }

        /// <summary>
        /// Belirtilen kimliğe sahip malzemeyi getirir.
        /// </summary>
        [HttpGet("{id}")]
        public async Task<IngredientDto> GetAsync(Guid id)
        {
            return await _ingredientAppService.GetAsync(id);
        }

        /// <summary>
        /// Filtreleme ve sayfalama kriterlerine göre malzeme listesini getirir.
        /// </summary>
        [HttpGet]
        public async Task<PagedResultDto<IngredientDto>> GetListAsync([FromQuery] GetIngredientListDto input)
        {
            return await _ingredientAppService.GetListAsync(input);
        }

        /// <summary>
        /// Açılır seçim listeleri (lookup/dropdown) için malzeme listesini getirir.
        /// </summary>
        [HttpGet("lookup")]
        public async Task<List<IngredientLookupDto>> GetLookupAsync()
        {
            return await _ingredientAppService.GetLookupAsync();
        }

        /// <summary>
        /// Aktif şubede kritik stok seviyesinin (yeniden sipariş noktası) altındaki malzemeleri önerilen sipariş miktarıyla birlikte getirir.
        /// </summary>
        [HttpGet("low-stock")]
        public async Task<List<LowStockIngredientDto>> GetLowStockListAsync()
        {
            return await _ingredientAppService.GetLowStockListAsync();
        }

        /// <summary>
        /// Şube stok veya aktiflik durumundan bağımsız olarak kiracı genelindeki malzeme tanımları listesini getirir.
        /// </summary>
        [HttpGet("definitions/lookup")]
        public async Task<List<IngredientDefinitionLookupDto>> GetDefinitionLookupAsync()
        {
            return await _ingredientAppService.GetDefinitionLookupAsync();
        }

        /// <summary>
        /// Aktif şubede son kullanma tarihi yaklaşan veya geçmiş malzeme partilerini (lot/batch) getirir (bkz. REST-176).
        /// </summary>
        [HttpGet("expiring-batches")]
        public async Task<List<ExpiringBatchDto>> GetExpiringBatchesAsync([FromQuery] int? withinDays)
        {
            return await _ingredientAppService.GetExpiringBatchesAsync(withinDays);
        }
    }
}
