using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Restaurant.Inventory.Dtos.SupplierDtos;
using Restaurant.Inventory.Services;
using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Volo.Abp;
using Volo.Abp.Application.Dtos;
using Volo.Abp.AspNetCore.Mvc;

namespace Restaurant.Inventory.Dtos
{
    [Area(InventoryRemoteServiceConsts.ModuleName)]
    [RemoteService(Name = InventoryRemoteServiceConsts.RemoteServiceName)]
    [Route("api/inventory/suppliers")]
    [Authorize]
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
        /// Get supplier by ID with its ingredient price list
        /// </summary>
        /// <param name="id">Supplier ID</param>
        [HttpGet("{id}/detail")]
        public async Task<SupplierDetailDto> GetDetailAsync(Guid id)
        {
            return await _supplierAppService.GetDetailAsync(id);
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
