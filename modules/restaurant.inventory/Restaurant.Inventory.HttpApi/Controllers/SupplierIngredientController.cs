using Microsoft.AspNetCore.Mvc;
using Restaurant.Inventory.Dtos.SupplierIngredientDtos;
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
    [Route("api/inventory/supplier-ingredients")]
    public class SupplierIngredientController : AbpControllerBase
    {
        private readonly ISupplierIngredientAppService _supplierIngredientAppService;

        public SupplierIngredientController(ISupplierIngredientAppService supplierIngredientAppService)
        {
            _supplierIngredientAppService = supplierIngredientAppService;
        }

        /// <summary>
        /// Get supplier ingredient price by ID
        /// </summary>
        [HttpGet("{id}")]
        public async Task<SupplierIngredientDto> GetAsync(Guid id)
        {
            return await _supplierIngredientAppService.GetAsync(id);
        }

        /// <summary>
        /// Get supplier ingredient price list with filtering and paging
        /// </summary>
        [HttpGet]
        public async Task<PagedResultDto<SupplierIngredientDto>> GetListAsync([FromQuery] GetSupplierIngredientListDto input)
        {
            return await _supplierIngredientAppService.GetListAsync(input);
        }

        /// <summary>
        /// Compare all suppliers' current prices for an ingredient definition, normalized per base unit
        /// </summary>
        [HttpGet("comparison")]
        public async Task<List<IngredientSupplierPriceComparisonDto>> GetPriceComparisonAsync(
            [FromQuery] Guid ingredientDefinitionId,
            [FromQuery] DateTime? asOfDate = null)
        {
            return await _supplierIngredientAppService.GetPriceComparisonAsync(ingredientDefinitionId, asOfDate);
        }

        /// <summary>
        /// Get the current, currency-validated price that would apply to a branch ingredient stock record
        /// </summary>
        [HttpGet("current-for-ingredient/{ingredientId}")]
        public async Task<SupplierIngredientDto?> GetCurrentPriceForIngredientAsync(
            Guid ingredientId,
            [FromQuery] DateTime? asOfDate = null)
        {
            return await _supplierIngredientAppService.GetCurrentPriceForIngredientAsync(ingredientId, asOfDate);
        }

        /// <summary>
        /// Get the current price for a supplier + ingredient definition pair (used to suggest a
        /// unit price when adding a purchase order line, REST-154)
        /// </summary>
        [HttpGet("current")]
        public async Task<SupplierIngredientDto?> GetCurrentPriceAsync(
            [FromQuery] Guid supplierId,
            [FromQuery] Guid ingredientDefinitionId,
            [FromQuery] DateTime? asOfDate = null)
        {
            return await _supplierIngredientAppService.GetCurrentPriceAsync(supplierId, ingredientDefinitionId, asOfDate);
        }

        /// <summary>
        /// Create new supplier ingredient price
        /// </summary>
        [HttpPost]
        public async Task<SupplierIngredientDto> CreateAsync([FromBody] CreateSupplierIngredientDto input)
        {
            return await _supplierIngredientAppService.CreateAsync(input);
        }

        /// <summary>
        /// Update existing supplier ingredient price
        /// </summary>
        [HttpPut("{id}")]
        public async Task<SupplierIngredientDto> UpdateAsync(Guid id, [FromBody] UpdateSupplierIngredientDto input)
        {
            return await _supplierIngredientAppService.UpdateAsync(id, input);
        }

        /// <summary>
        /// Delete supplier ingredient price (soft delete)
        /// </summary>
        [HttpDelete("{id}")]
        public async Task DeleteAsync(Guid id)
        {
            await _supplierIngredientAppService.DeleteAsync(id);
        }
    }
}
