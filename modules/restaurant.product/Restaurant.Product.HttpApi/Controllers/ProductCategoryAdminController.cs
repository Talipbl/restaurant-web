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
    /// Ürün kategorilerinin YÖNETİMİ — yalnız bulut host'unda yayınlanır (bkz. REST-325).
    /// Okuma yüzeyi <see cref="ProductCategoryController"/>'dadır.
    /// </summary>
    [Area(ProductRemoteServiceConsts.ModuleName)]
    [RemoteService(Name = ProductRemoteServiceConsts.RemoteServiceName)]
    [Route("api/products/categories")]
    public class ProductCategoryAdminController : AbpControllerBase
    {
        private readonly IProductCategoryAppService _categoryAppService;

        public ProductCategoryAdminController(IProductCategoryAppService categoryAppService)
        {
            _categoryAppService = categoryAppService;
        }

        /// <summary>
        /// Yeni bir ürün kategorisi oluşturur.
        /// </summary>
        [HttpPost]
        public async Task<ProductCategoryDto> CreateAsync([FromBody] CreateProductCategoryDto input)
        {
            return await _categoryAppService.CreateAsync(input);
        }

        /// <summary>
        /// Belirtilen kimliğe sahip ürün kategorisini günceller.
        /// </summary>
        [HttpPut("{id}")]
        public async Task<ProductCategoryDto> UpdateAsync(Guid id, [FromBody] UpdateProductCategoryDto input)
        {
            return await _categoryAppService.UpdateAsync(id, input);
        }

        /// <summary>
        /// Belirtilen kimliğe sahip ürün kategorisini siler.
        /// </summary>
        [HttpDelete("{id}")]
        public async Task DeleteAsync(Guid id)
        {
            await _categoryAppService.DeleteAsync(id);
        }

        /// <summary>
        /// Ürün kategorisini aktif duruma getirir.
        /// </summary>
        [HttpPost("{id}/activate")]
        public async Task<ProductCategoryDto> ActivateAsync(Guid id)
        {
            return await _categoryAppService.ActivateAsync(id);
        }

        /// <summary>
        /// Ürün kategorisini pasif duruma getirir.
        /// </summary>
        [HttpPost("{id}/deactivate")]
        public async Task<ProductCategoryDto> DeactivateAsync(Guid id)
        {
            return await _categoryAppService.DeactivateAsync(id);
        }
    }
}
