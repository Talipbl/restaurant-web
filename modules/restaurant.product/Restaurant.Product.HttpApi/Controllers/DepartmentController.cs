using Microsoft.AspNetCore.Mvc;
using Restaurant.Products.Dtos;
using Restaurant.Products.Services;
using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Volo.Abp;
using Volo.Abp.Application.Dtos;
using Volo.Abp.AspNetCore.Mvc;

namespace Restaurant.Products.Controllers
{
    /// <summary>bkz. IDepartmentAppService sınıf üstü açıklaması (REST-218) - şube bazında tanımlanan gelir merkezi (bar/mutfak/vb) yönetimi.</summary>
    [Area(ProductRemoteServiceConsts.ModuleName)]
    [RemoteService(Name = ProductRemoteServiceConsts.RemoteServiceName)]
    [Route("api/products/departments")]
    public class DepartmentController : AbpControllerBase
    {
        private readonly IDepartmentAppService _departmentAppService;

        public DepartmentController(IDepartmentAppService departmentAppService)
        {
            _departmentAppService = departmentAppService;
        }

        /// <summary>
        /// Get department by ID
        /// </summary>
        [HttpGet("{id}")]
        public async Task<DepartmentDto> GetAsync(Guid id)
        {
            return await _departmentAppService.GetAsync(id);
        }

        /// <summary>
        /// Get department list with filtering and paging
        /// </summary>
        [HttpGet]
        public async Task<PagedResultDto<DepartmentDto>> GetListAsync([FromQuery] GetDepartmentListInput input)
        {
            return await _departmentAppService.GetListAsync(input);
        }

        /// <summary>
        /// Get department lookup (for dropdowns)
        /// </summary>
        [HttpGet("lookup")]
        public async Task<List<DepartmentLookupDto>> GetLookupAsync()
        {
            return await _departmentAppService.GetLookupAsync();
        }

        /// <summary>
        /// Create new department
        /// </summary>
        [HttpPost]
        public async Task<DepartmentDto> CreateAsync([FromBody] CreateDepartmentDto input)
        {
            return await _departmentAppService.CreateAsync(input);
        }

        /// <summary>
        /// Update existing department
        /// </summary>
        [HttpPut("{id}")]
        public async Task<DepartmentDto> UpdateAsync(Guid id, [FromBody] UpdateDepartmentDto input)
        {
            return await _departmentAppService.UpdateAsync(id, input);
        }

        /// <summary>
        /// Delete department (bağlı bir ProductVariant varsa reddedilir)
        /// </summary>
        [HttpDelete("{id}")]
        public async Task DeleteAsync(Guid id)
        {
            await _departmentAppService.DeleteAsync(id);
        }

        /// <summary>
        /// Activate department
        /// </summary>
        [HttpPost("{id}/activate")]
        public async Task<DepartmentDto> ActivateAsync(Guid id)
        {
            return await _departmentAppService.ActivateAsync(id);
        }

        /// <summary>
        /// Deactivate department
        /// </summary>
        [HttpPost("{id}/deactivate")]
        public async Task<DepartmentDto> DeactivateAsync(Guid id)
        {
            return await _departmentAppService.DeactivateAsync(id);
        }

        /// <summary>bkz. REST-219 - verilen varyantların her biri için departman bilgisini toplu getirir (cross-module raporlama için).</summary>
        [HttpGet("variant-departments")]
        public async Task<List<VariantDepartmentDto>> GetVariantDepartmentsAsync([FromQuery] List<Guid> productVariantIds)
        {
            return await _departmentAppService.GetVariantDepartmentsAsync(productVariantIds);
        }
    }
}
