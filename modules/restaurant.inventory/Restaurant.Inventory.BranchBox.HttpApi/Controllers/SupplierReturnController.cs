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
    /// Tedarikçi iadelerinin ve iade özetlerinin OKUNMASI — kutuya aktarılan geçmişin yerel ekranlarda görüntülenmesi
    /// için. Yazma fiilleri <c>SupplierReturnAdminController</c>'dadır ve yalnız bulut
    /// host'unda yayınlanır (bkz. REST-325).
    ///
    /// <para>
    /// Kutuda stok YAZMASI yoktur: bu uçların hiçbiri <c>[SyncCommand]</c> taşımıyor,
    /// yani şubede üretilen belge buluta hiç gitmez. Şubede fiilen gerçekleşen stok
    /// işlemlerinin kutuya taşınması REST-329'un konusudur.
    /// </para>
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
    }
}
