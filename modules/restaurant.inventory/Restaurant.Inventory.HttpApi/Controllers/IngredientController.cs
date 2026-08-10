using Microsoft.AspNetCore.Mvc;
using Restaurant.Inventory.Dtos;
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
    [Route("api/inventory/ingredients")]
    public class IngredientController : AbpControllerBase
    {
        private readonly IIngredientAppService _ingredientAppService;

        public IngredientController(IIngredientAppService ingredientAppService)
        {
            _ingredientAppService = ingredientAppService;
        }

        /// <summary>
        /// Get ingredient by ID
        /// </summary>
        /// <param name="id">Ingredient ID</param>
        [HttpGet("{id}")]
        public async Task<IngredientDto> GetAsync(Guid id)
        {
            return await _ingredientAppService.GetAsync(id);
        }

        /// <summary>
        /// Get ingredient list with filtering and paging
        /// </summary>
        [HttpGet]
        public async Task<PagedResultDto<IngredientDto>> GetListAsync([FromQuery] GetIngredientListDto input)
        {
            return await _ingredientAppService.GetListAsync(input);
        }

        /// <summary>
        /// Get ingredient lookup (for dropdowns)
        /// </summary>
        [HttpGet("lookup")]
        public async Task<List<IngredientLookupDto>> GetLookupAsync()
        {
            return await _ingredientAppService.GetLookupAsync();
        }

        /// <summary>
        /// Get ambient branch's low-stock (below reorder point) ingredients with suggested order quantity
        /// </summary>
        [HttpGet("low-stock")]
        public async Task<List<LowStockIngredientDto>> GetLowStockListAsync()
        {
            return await _ingredientAppService.GetLowStockListAsync();
        }

        /// <summary>
        /// Get tenant-wide ingredient definition lookup (branch stock/active durumundan bağımsız)
        /// </summary>
        [HttpGet("definitions/lookup")]
        public async Task<List<IngredientDefinitionLookupDto>> GetDefinitionLookupAsync()
        {
            return await _ingredientAppService.GetDefinitionLookupAsync();
        }

        /// <summary>
        /// Get ambient branch's batches with expiration date within the warning threshold (or already expired) - bkz. REST-176
        /// </summary>
        [HttpGet("expiring-batches")]
        public async Task<List<ExpiringBatchDto>> GetExpiringBatchesAsync([FromQuery] int? withinDays)
        {
            return await _ingredientAppService.GetExpiringBatchesAsync(withinDays);
        }

        /// <summary>
        /// Create new ingredient
        /// </summary>
        [HttpPost]
        public async Task<IngredientDto> CreateAsync([FromBody] CreateIngredientDto input)
        {
            return await _ingredientAppService.CreateAsync(input);
        }

        /// <summary>
        /// Update existing ingredient
        /// </summary>
        /// <param name="id">Ingredient ID</param>
        /// <param name="input">Update data</param>
        [HttpPut("{id}")]
        public async Task<IngredientDto> UpdateAsync(Guid id, [FromBody] UpdateIngredientDto input)
        {
            return await _ingredientAppService.UpdateAsync(id, input);
        }

        /// <summary>
        /// Delete ingredient (soft delete)
        /// </summary>
        /// <param name="id">Ingredient ID</param>
        [HttpDelete("{id}")]
        public async Task DeleteAsync(Guid id)
        {
            await _ingredientAppService.DeleteAsync(id);
        }

        /// <summary>
        /// Activate ingredient
        /// </summary>
        /// <param name="id">Ingredient ID</param>
        [HttpPost("{id}/activate")]
        public async Task<IngredientDto> ActivateAsync(Guid id)
        {
            return await _ingredientAppService.ActivateAsync(id);
        }

        /// <summary>
        /// Deactivate ingredient
        /// </summary>
        /// <param name="id">Ingredient ID</param>
        [HttpPost("{id}/deactivate")]
        public async Task<IngredientDto> DeactivateAsync(Guid id)
        {
            return await _ingredientAppService.DeactivateAsync(id);
        }

        /// <summary>
        /// Add a unit conversion to an ingredient
        /// </summary>
        /// <param name="id">Ingredient ID</param>
        [HttpPost("{id}/unit-conversions")]
        public async Task<IngredientDto> AddUnitConversionAsync(Guid id, [FromBody] CreateIngredientUnitConversionDto input)
        {
            return await _ingredientAppService.AddUnitConversionAsync(id, input);
        }

        /// <summary>
        /// Remove a unit conversion from an ingredient
        /// </summary>
        /// <param name="id">Ingredient ID</param>
        /// <param name="unitCode">Unit code to remove</param>
        [HttpDelete("{id}/unit-conversions/{unitCode}")]
        public async Task<IngredientDto> RemoveUnitConversionAsync(Guid id, string unitCode)
        {
            return await _ingredientAppService.RemoveUnitConversionAsync(id, unitCode);
        }
    }
}
