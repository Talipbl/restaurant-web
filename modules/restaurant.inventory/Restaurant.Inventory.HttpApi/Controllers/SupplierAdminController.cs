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
    /// Tedarikçi tanımı yönetimi — yalnız bulut host'unda yayınlanır (bkz. REST-325).
    /// Kutuda yayınlanan okuma yüzeyi <see cref="SupplierController"/>'dadır.
    /// </summary>
    [Area(InventoryRemoteServiceConsts.ModuleName)]
    [RemoteService(Name = InventoryRemoteServiceConsts.RemoteServiceName)]
    [Route("api/inventory/suppliers")]
    [Authorize]
    public class SupplierAdminController : AbpControllerBase
    {
        private readonly ISupplierAppService _supplierAppService;

        public SupplierAdminController(ISupplierAppService supplierAppService)
        {
            _supplierAppService = supplierAppService;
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
