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
    /// Ürün kategorilerinin (paylaşılan ana veri) yönetimini sağlayan HTTP uç noktaları.
    /// </summary>
    [Area(ProductRemoteServiceConsts.ModuleName)]
    [RemoteService(Name = ProductRemoteServiceConsts.RemoteServiceName)]
    [Route("api/products/categories")]
    public class ProductCategoryController : AbpControllerBase
    {
        private readonly IProductCategoryAppService _categoryAppService;

        public ProductCategoryController(IProductCategoryAppService categoryAppService)
        {
            _categoryAppService = categoryAppService;
        }

        /// <summary>
        /// Belirtilen kimliğe sahip ürün kategorisini getirir.
        /// </summary>
        [HttpGet("{id}")]
        public async Task<ProductCategoryDto> GetAsync(Guid id)
        {
            return await _categoryAppService.GetAsync(id);
        }

        /// <summary>
        /// Filtreleme ve sayfalama kriterlerine göre ürün kategorileri listesini getirir.
        /// </summary>
        [HttpGet]
        public async Task<PagedResultDto<ProductCategoryDto>> GetListAsync([FromQuery] GetProductCategoryListInput input)
        {
            return await _categoryAppService.GetListAsync(input);
        }

        /// <summary>
        /// Açılır seçim listeleri (lookup/dropdown) için kategori listesini getirir.
        /// </summary>
        [HttpGet("lookup")]
        public async Task<List<ProductCategoryLookupDto>> GetLookupAsync()
        {
            return await _categoryAppService.GetLookupAsync();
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

        /// <summary>bkz. REST-222 - verilen varyantların her biri için kategori bilgisini toplu getirir (cross-module raporlama için).</summary>
        [HttpGet("variant-categories")]
        public async Task<List<VariantCategoryDto>> GetVariantCategoriesAsync([FromQuery] List<Guid> productVariantIds)
        {
            return await _categoryAppService.GetVariantCategoriesAsync(productVariantIds);
        }
    }
}
