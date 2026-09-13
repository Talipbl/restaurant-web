using Microsoft.AspNetCore.Mvc;
using Restaurant.Products.Dtos;
using Restaurant.Products.Services;
using System;
using System.Threading.Tasks;
using Volo.Abp;
using Volo.Abp.AspNetCore.Mvc;

namespace Restaurant.Products.Controllers
{
    /// <summary>
    /// Departmanların (gelir merkezi) YÖNETİMİ — yalnız bulut host'unda yayınlanır
    /// (bkz. REST-325). Okuma yüzeyi <see cref="DepartmentController"/>'dadır.
    /// </summary>
    [Area(ProductRemoteServiceConsts.ModuleName)]
    [RemoteService(Name = ProductRemoteServiceConsts.RemoteServiceName)]
    [Route("api/products/departments")]
    public class DepartmentAdminController : AbpControllerBase
    {
        private readonly IDepartmentAppService _departmentAppService;

        public DepartmentAdminController(IDepartmentAppService departmentAppService)
        {
            _departmentAppService = departmentAppService;
        }

        /// <summary>
        /// Yeni bir departman oluşturur.
        /// </summary>
        [HttpPost]
        public async Task<DepartmentDto> CreateAsync([FromBody] CreateDepartmentDto input)
        {
            return await _departmentAppService.CreateAsync(input);
        }

        /// <summary>
        /// Belirtilen kimliğe sahip departmanı günceller.
        /// </summary>
        [HttpPut("{id}")]
        public async Task<DepartmentDto> UpdateAsync(Guid id, [FromBody] UpdateDepartmentDto input)
        {
            return await _departmentAppService.UpdateAsync(id, input);
        }

        /// <summary>
        /// Belirtilen kimliğe sahip departmanı siler (bağlı bir ürün varyantı varsa işlem reddedilir).
        /// </summary>
        [HttpDelete("{id}")]
        public async Task DeleteAsync(Guid id)
        {
            await _departmentAppService.DeleteAsync(id);
        }

        /// <summary>
        /// Departmanı aktif duruma getirir.
        /// </summary>
        [HttpPost("{id}/activate")]
        public async Task<DepartmentDto> ActivateAsync(Guid id)
        {
            return await _departmentAppService.ActivateAsync(id);
        }

        /// <summary>
        /// Departmanı pasif duruma getirir.
        /// </summary>
        [HttpPost("{id}/deactivate")]
        public async Task<DepartmentDto> DeactivateAsync(Guid id)
        {
            return await _departmentAppService.DeactivateAsync(id);
        }
    }
}
