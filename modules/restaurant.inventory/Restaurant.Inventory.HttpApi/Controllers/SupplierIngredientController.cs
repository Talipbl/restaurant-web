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
    /// <summary>
    /// Tedarikçi-malzeme fiyat anlaşmaları, karşılaştırmalı fiyat analizleri ve güncel fiyat çözümleme HTTP uç noktaları.
    /// </summary>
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
        /// Belirtilen kimliğe sahip tedarikçi malzeme fiyat kaydını getirir.
        /// </summary>
        [HttpGet("{id}")]
        public async Task<SupplierIngredientDto> GetAsync(Guid id)
        {
            return await _supplierIngredientAppService.GetAsync(id);
        }

        /// <summary>
        /// Filtreleme ve sayfalama kriterlerine göre tedarikçi malzeme fiyatları listesini getirir.
        /// </summary>
        [HttpGet]
        public async Task<PagedResultDto<SupplierIngredientDto>> GetListAsync([FromQuery] GetSupplierIngredientListDto input)
        {
            return await _supplierIngredientAppService.GetListAsync(input);
        }

        /// <summary>
        /// Bir malzeme tanımı için tüm tedarikçilerin güncel fiyatlarını ana birim bazında normalize ederek karşılaştırır.
        /// </summary>
        [HttpGet("comparison")]
        public async Task<List<IngredientSupplierPriceComparisonDto>> GetPriceComparisonAsync(
            [FromQuery] Guid ingredientDefinitionId,
            [FromQuery] DateTime? asOfDate = null)
        {
            return await _supplierIngredientAppService.GetPriceComparisonAsync(ingredientDefinitionId, asOfDate);
        }

        /// <summary>
        /// Şube malzeme stok kaydı için geçerli olan güncel fiyat bilgisini getirir.
        /// </summary>
        [HttpGet("current-for-ingredient/{ingredientId}")]
        public async Task<SupplierIngredientDto?> GetCurrentPriceForIngredientAsync(
            Guid ingredientId,
            [FromQuery] DateTime? asOfDate = null)
        {
            return await _supplierIngredientAppService.GetCurrentPriceForIngredientAsync(ingredientId, asOfDate);
        }

        /// <summary>
        /// Belirtilen tedarikçi ve malzeme tanımı ikilisi için geçerli güncel fiyatı getirir (satınalma sipariş satırı önerisi için, bkz. REST-154).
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
        /// Yeni bir tedarikçi malzeme fiyat anlaşması oluşturur.
        /// </summary>
        [HttpPost]
        public async Task<SupplierIngredientDto> CreateAsync([FromBody] CreateSupplierIngredientDto input)
        {
            return await _supplierIngredientAppService.CreateAsync(input);
        }

        /// <summary>
        /// Belirtilen kimliğe sahip tedarikçi malzeme fiyat anlaşmasını günceller.
        /// </summary>
        [HttpPut("{id}")]
        public async Task<SupplierIngredientDto> UpdateAsync(Guid id, [FromBody] UpdateSupplierIngredientDto input)
        {
            return await _supplierIngredientAppService.UpdateAsync(id, input);
        }

        /// <summary>
        /// Belirtilen kimliğe sahip tedarikçi malzeme fiyat anlaşmasını siler (soft delete).
        /// </summary>
        [HttpDelete("{id}")]
        public async Task DeleteAsync(Guid id)
        {
            await _supplierIngredientAppService.DeleteAsync(id);
        }
    }
}
