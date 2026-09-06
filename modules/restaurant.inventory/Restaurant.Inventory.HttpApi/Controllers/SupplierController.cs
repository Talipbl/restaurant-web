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

namespace Restaurant.Inventory.Controllers
{
    /// <summary>
    /// Malzeme tedarikçilerinin tanımlanması ve yönetimini sağlayan HTTP uç noktaları.
    /// </summary>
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
        /// Belirtilen kimliğe sahip tedarikçiyi getirir.
        /// </summary>
        [HttpGet("{id}")]
        public async Task<SupplierDto> GetAsync(Guid id)
        {
            return await _supplierAppService.GetAsync(id);
        }

        /// <summary>
        /// Belirtilen kimliğe sahip tedarikçiyi malzeme fiyat listesiyle birlikte getirir.
        /// </summary>
        [HttpGet("{id}/detail")]
        public async Task<SupplierDetailDto> GetDetailAsync(Guid id)
        {
            return await _supplierAppService.GetDetailAsync(id);
        }

        /// <summary>
        /// Filtreleme ve sayfalama kriterlerine göre tedarikçiler listesini getirir.
        /// </summary>
        [HttpGet]
        public async Task<PagedResultDto<SupplierDto>> GetListAsync(
            [FromQuery] GetSupplierListDto input)
        {
            return await _supplierAppService.GetListAsync(input);
        }

        /// <summary>
        /// Açılır seçim listeleri (lookup/dropdown) için tedarikçi listesini getirir.
        /// </summary>
        [HttpGet("lookup")]
        public async Task<List<SupplierLookupDto>> GetLookupAsync()
        {
            return await _supplierAppService.GetLookupAsync();
        }

        /// <summary>
        /// Yeni bir tedarikçi oluşturur.
        /// </summary>
        [HttpPost]
        public async Task<SupplierDto> CreateAsync(
            [FromBody] CreateSupplierDto input)
        {
            return await _supplierAppService.CreateAsync(input);
        }

        /// <summary>
        /// Belirtilen kimliğe sahip tedarikçiyi günceller.
        /// </summary>
        [HttpPut("{id}")]
        public async Task<SupplierDto> UpdateAsync(
            Guid id,
            [FromBody] UpdateSupplierDto input)
        {
            return await _supplierAppService.UpdateAsync(id, input);
        }

        /// <summary>
        /// Belirtilen kimliğe sahip tedarikçiyi siler (soft delete).
        /// </summary>
        [HttpDelete("{id}")]
        public async Task DeleteAsync(Guid id)
        {
            await _supplierAppService.DeleteAsync(id);
        }

        /// <summary>
        /// Tedarikçiyi aktif duruma getirir.
        /// </summary>
        [HttpPost("{id}/activate")]
        public async Task<SupplierDto> ActivateAsync(Guid id)
        {
            return await _supplierAppService.ActivateAsync(id);
        }

        /// <summary>
        /// Tedarikçiyi pasif duruma getirir.
        /// </summary>
        [HttpPost("{id}/deactivate")]
        public async Task<SupplierDto> DeactivateAsync(Guid id)
        {
            return await _supplierAppService.DeactivateAsync(id);
        }
    }
}
