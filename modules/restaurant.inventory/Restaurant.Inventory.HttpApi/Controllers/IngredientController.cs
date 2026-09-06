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
    /// Hammaddelerin (malzemelerin), birim dönüşümlerinin ve stok durumlarının yönetimini sağlayan HTTP uç noktaları.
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

        /// <summary>
        /// Yeni bir malzeme oluşturur.
        /// </summary>
        [HttpPost]
        public async Task<IngredientDto> CreateAsync([FromBody] CreateIngredientDto input)
        {
            return await _ingredientAppService.CreateAsync(input);
        }

        /// <summary>
        /// Belirtilen kimliğe sahip malzemeyi günceller.
        /// </summary>
        [HttpPut("{id}")]
        public async Task<IngredientDto> UpdateAsync(Guid id, [FromBody] UpdateIngredientDto input)
        {
            return await _ingredientAppService.UpdateAsync(id, input);
        }

        /// <summary>
        /// Belirtilen kimliğe sahip malzemeyi siler (soft delete).
        /// </summary>
        [HttpDelete("{id}")]
        public async Task DeleteAsync(Guid id)
        {
            await _ingredientAppService.DeleteAsync(id);
        }

        /// <summary>
        /// Malzemeyi aktif duruma getirir.
        /// </summary>
        [HttpPost("{id}/activate")]
        public async Task<IngredientDto> ActivateAsync(Guid id)
        {
            return await _ingredientAppService.ActivateAsync(id);
        }

        /// <summary>
        /// Malzemeyi pasif duruma getirir.
        /// </summary>
        [HttpPost("{id}/deactivate")]
        public async Task<IngredientDto> DeactivateAsync(Guid id)
        {
            return await _ingredientAppService.DeactivateAsync(id);
        }

        /// <summary>
        /// Malzemeye yeni bir birim dönüşümü tanımlar.
        /// </summary>
        [HttpPost("{id}/unit-conversions")]
        public async Task<IngredientDto> AddUnitConversionAsync(Guid id, [FromBody] CreateIngredientUnitConversionDto input)
        {
            return await _ingredientAppService.AddUnitConversionAsync(id, input);
        }

        /// <summary>
        /// Malzemeden belirtilen birim dönüşümünü kaldırır.
        /// </summary>
        [HttpDelete("{id}/unit-conversions/{unitCode}")]
        public async Task<IngredientDto> RemoveUnitConversionAsync(Guid id, string unitCode)
        {
            return await _ingredientAppService.RemoveUnitConversionAsync(id, unitCode);
        }
    }
}
