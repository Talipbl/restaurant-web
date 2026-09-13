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
    /// <summary>
    /// Departmanların (gelir merkezi: bar, mutfak vb.) POS yüzeyi (yalnız okuma). Sipariş satırı
    /// yönlendirmesi bu tanımları okur. Yönetim fiilleri
    /// <c>DepartmentAdminController</c>'dadır (bkz. REST-325).
    /// </summary>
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
        /// Belirtilen kimliğe sahip departmanı getirir.
        /// </summary>
        [HttpGet("{id}")]
        public async Task<DepartmentDto> GetAsync(Guid id)
        {
            return await _departmentAppService.GetAsync(id);
        }

        /// <summary>
        /// Filtreleme ve sayfalama kriterlerine göre departman listesini getirir.
        /// </summary>
        [HttpGet]
        public async Task<PagedResultDto<DepartmentDto>> GetListAsync([FromQuery] GetDepartmentListInput input)
        {
            return await _departmentAppService.GetListAsync(input);
        }

        /// <summary>
        /// Açılır seçim listeleri (lookup/dropdown) için departman listesini getirir.
        /// </summary>
        [HttpGet("lookup")]
        public async Task<List<DepartmentLookupDto>> GetLookupAsync()
        {
            return await _departmentAppService.GetLookupAsync();
        }

        /// <summary>bkz. REST-219 - verilen varyantların her biri için departman bilgisini toplu getirir (cross-module raporlama için).</summary>
        [HttpGet("variant-departments")]
        public async Task<List<VariantDepartmentDto>> GetVariantDepartmentsAsync([FromQuery] List<Guid> productVariantIds)
        {
            return await _departmentAppService.GetVariantDepartmentsAsync(productVariantIds);
        }
    }
}
