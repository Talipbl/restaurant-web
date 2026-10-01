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
    /// Tedarikçi tanımlarının OKUNMASI — kutuya aktarılan geçmişin yerel ekranlarda görüntülenmesi
    /// için. Yazma fiilleri <c>SupplierAdminController</c>'dadır ve yalnız bulut
    /// host'unda yayınlanır (bkz. REST-325).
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
    }
}
