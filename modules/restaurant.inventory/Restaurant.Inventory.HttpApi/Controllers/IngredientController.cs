using Microsoft.AspNetCore.Mvc;
using Restaurant.Inventory.DTOs.SupplierDtos;
using Restaurant.Inventory.Services;
using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Volo.Abp;
using Volo.Abp.Application.Dtos;
using Volo.Abp.AspNetCore.Mvc;

namespace Restaurant.Inventory.DTOs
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
    }

    [Area(InventoryRemoteServiceConsts.ModuleName)]
    [RemoteService(Name = InventoryRemoteServiceConsts.RemoteServiceName)]
    [Route("api/inventory/suppliers")]
    public class SupplierController : AbpControllerBase
    {
        private readonly ISupplierAppService _supplierAppService;

        public SupplierController(ISupplierAppService supplierAppService)
        {
            _supplierAppService = supplierAppService;
        }

        /// <summary>
        /// Get supplier by ID
        /// </summary>
        /// <param name="id">Supplier ID</param>
        [HttpGet("{id}")]
        public async Task<SupplierDto> GetAsync(Guid id)
        {
            return await _supplierAppService.GetAsync(id);
        }

        /// <summary>
        /// Get supplier list with filtering and paging
        /// </summary>
        [HttpGet]
        public async Task<PagedResultDto<SupplierDto>> GetListAsync(
            [FromQuery] GetSupplierListDto input)
        {
            return await _supplierAppService.GetListAsync(input);
        }

        /// <summary>
        /// Get supplier lookup (for dropdowns)
        /// </summary>
        [HttpGet("lookup")]
        public async Task<List<SupplierLookupDto>> GetLookupAsync()
        {
            return await _supplierAppService.GetLookupAsync();
        }

        /// <summary>
        /// Create new supplier
        /// </summary>
        [HttpPost]
        public async Task<SupplierDto> CreateAsync(
            [FromBody] CreateSupplierDto input)
        {
            return await _supplierAppService.CreateAsync(input);
        }

        /// <summary>
        /// Update existing supplier
        /// </summary>
        /// <param name="id">Supplier ID</param>
        /// <param name="input">Update data</param>
        [HttpPut("{id}")]
        public async Task<SupplierDto> UpdateAsync(
            Guid id,
            [FromBody] UpdateSupplierDto input)
        {
            return await _supplierAppService.UpdateAsync(id, input);
        }

        /// <summary>
        /// Delete supplier (soft delete)
        /// </summary>
        /// <param name="id">Supplier ID</param>
        [HttpDelete("{id}")]
        public async Task DeleteAsync(Guid id)
        {
            await _supplierAppService.DeleteAsync(id);
        }

        /// <summary>
        /// Activate supplier
        /// </summary>
        /// <param name="id">Supplier ID</param>
        [HttpPost("{id}/activate")]
        public async Task<SupplierDto> ActivateAsync(Guid id)
        {
            return await _supplierAppService.ActivateAsync(id);
        }

        /// <summary>
        /// Deactivate supplier
        /// </summary>
        /// <param name="id">Supplier ID</param>
        [HttpPost("{id}/deactivate")]
        public async Task<SupplierDto> DeactivateAsync(Guid id)
        {
            return await _supplierAppService.DeactivateAsync(id);
        }
    }
}
