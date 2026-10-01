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
    /// Tedarikçi iadesi oluşturma — yalnız bulut host'unda yayınlanır (bkz. REST-325).
    /// Kutuda yayınlanan okuma yüzeyi <see cref="SupplierReturnController"/>'dadır.
    /// </summary>
    [Area(InventoryRemoteServiceConsts.ModuleName)]
    [RemoteService(Name = InventoryRemoteServiceConsts.RemoteServiceName)]
    [Route("api/inventory/supplier-returns")]
    public class SupplierReturnAdminController : AbpControllerBase
    {
        private readonly ISupplierReturnAppService _supplierReturnAppService;

        public SupplierReturnAdminController(ISupplierReturnAppService supplierReturnAppService)
        {
            _supplierReturnAppService = supplierReturnAppService;
        }

        /// <summary>
        /// Yeni bir tedarikçi iade kaydı oluşturur ve stoktan düşümünü yapar.
        /// </summary>
        [HttpPost]
        public async Task<SupplierReturnDto> CreateAsync([FromBody] CreateSupplierReturnDto input)
        {
            return await _supplierReturnAppService.CreateAsync(input);
        }
    }
}
