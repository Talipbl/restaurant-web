using Microsoft.AspNetCore.Mvc;
using Restaurant.Inventory.Dtos.SupplierReturnDtos;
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
    /// Tedarikçi iade geçmişini, özetleri ve REST-329 ile kutu otoritesine alınan iade
    /// oluşturmayı yayınlar. Yazma aynı transaction'da sync outbox'a kaydedilir.
    /// </summary>
    [Area(InventoryRemoteServiceConsts.ModuleName)]
    [RemoteService(Name = InventoryRemoteServiceConsts.RemoteServiceName)]
    [Route("api/inventory/supplier-returns")]
    public class SupplierReturnController : AbpControllerBase
    {
        private readonly ISupplierReturnAppService _supplierReturnAppService;

        public SupplierReturnController(ISupplierReturnAppService supplierReturnAppService)
        {
            _supplierReturnAppService = supplierReturnAppService;
        }

        /// <summary>
        /// Belirtilen kimliğe sahip tedarikçi iade kaydını getirir.
        /// </summary>
        [HttpGet("{id}")]
        public async Task<SupplierReturnDto> GetAsync(Guid id)
        {
            return await _supplierReturnAppService.GetAsync(id);
        }

        /// <summary>
        /// Filtreleme ve sayfalama kriterlerine göre tedarikçi iadeleri listesini getirir.
        /// </summary>
        [HttpGet]
        public async Task<PagedResultDto<SupplierReturnDto>> GetListAsync([FromQuery] GetSupplierReturnListDto input)
        {
            return await _supplierReturnAppService.GetListAsync(input);
        }

        /// <summary>
        /// Tedarikçi bazında gruplanmış iade özet bilgilerini getirir.
        /// </summary>
        [HttpGet("summary-by-supplier")]
        public async Task<List<SupplierReturnSupplierSummaryDto>> GetSummaryBySupplierAsync([FromQuery] GetSupplierReturnSummaryDto input)
        {
            return await _supplierReturnAppService.GetSummaryBySupplierAsync(input);
        }

        [HttpPost]
        public Task<SupplierReturnDto> CreateAsync([FromBody] CreateSupplierReturnDto input) =>
            _supplierReturnAppService.CreateAsync(input);
    }
}
