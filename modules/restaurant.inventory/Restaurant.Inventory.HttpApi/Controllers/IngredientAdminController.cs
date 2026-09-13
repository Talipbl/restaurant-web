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
    /// Hammadde tanımı ve birim dönüşümü yönetimi — yalnız bulut host'unda yayınlanır (bkz. REST-325).
    /// Kutuda yayınlanan okuma yüzeyi <see cref="IngredientController"/>'dadır.
    /// </summary>
    [Area(InventoryRemoteServiceConsts.ModuleName)]
    [RemoteService(Name = InventoryRemoteServiceConsts.RemoteServiceName)]
    [Route("api/inventory/ingredients")]
    public class IngredientAdminController : AbpControllerBase
    {
        private readonly IIngredientAppService _ingredientAppService;

        public IngredientAdminController(IIngredientAppService ingredientAppService)
        {
            _ingredientAppService = ingredientAppService;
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
