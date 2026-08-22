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

        [HttpGet("{id}")]
        public async Task<SupplierReturnDto> GetAsync(Guid id)
        {
            return await _supplierReturnAppService.GetAsync(id);
        }

        [HttpGet]
        public async Task<PagedResultDto<SupplierReturnDto>> GetListAsync([FromQuery] GetSupplierReturnListDto input)
        {
            return await _supplierReturnAppService.GetListAsync(input);
        }

        [HttpPost]
        public async Task<SupplierReturnDto> CreateAsync([FromBody] CreateSupplierReturnDto input)
        {
            return await _supplierReturnAppService.CreateAsync(input);
        }

        [HttpGet("summary-by-supplier")]
        public async Task<List<SupplierReturnSupplierSummaryDto>> GetSummaryBySupplierAsync([FromQuery] GetSupplierReturnSummaryDto input)
        {
            return await _supplierReturnAppService.GetSummaryBySupplierAsync(input);
        }
    }
}
