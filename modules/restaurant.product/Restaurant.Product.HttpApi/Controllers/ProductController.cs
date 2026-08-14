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
    [Area(ProductRemoteServiceConsts.ModuleName)]
    [RemoteService(Name = ProductRemoteServiceConsts.RemoteServiceName)]
    [Route("api/products")]
    public class ProductController : AbpControllerBase
    {
        private readonly IProductsAppService _productAppService;
        private readonly IProductAvailabilityAppService _productAvailabilityAppService;

        public ProductController(IProductsAppService productAppService, IProductAvailabilityAppService productAvailabilityAppService)
        {
            _productAppService = productAppService;
            _productAvailabilityAppService = productAvailabilityAppService;
        }

        /// <summary>
        /// Get product by ID
        /// </summary>
        [HttpGet("{id}")]
        public async Task<ProductDto> GetAsync(Guid id)
        {
            return await _productAppService.GetAsync(id);
        }

        /// <summary>
        /// Get product list with filtering and paging
        /// </summary>
        [HttpGet]
        public async Task<PagedResultDto<ProductDto>> GetListAsync(GetProductListInput input)
        {
            return await _productAppService.GetListAsync(input);
        }

        /// <summary>
        /// Get product lookup (for dropdowns)
        /// </summary>
        [HttpGet("lookup")]
        public async Task<List<ProductLookupDto>> GetLookupAsync()
        {
            return await _productAppService.GetLookupAsync();
        }

        /// <summary>
        /// Get products available (satışa açık) in the given organization unit
        /// </summary>
        [HttpGet("available/{organizationUnitId}")]
        public async Task<PagedResultDto<ProductDto>> GetAvailableProductsAsync(Guid organizationUnitId, [FromQuery] GetProductListInput input)
        {
            return await _productAvailabilityAppService.GetAvailableProductsAsync(organizationUnitId, input);
        }

        /// <summary>
        /// Create new product
        /// </summary>
        [HttpPost]
        public async Task<ProductDto> CreateAsync([FromBody] CreateProductDto input)
        {
            return await _productAppService.CreateAsync(input);
        }

        /// <summary>
        /// Update existing product
        /// </summary>
        [HttpPut("{id}")]
        public async Task<ProductDto> UpdateAsync(Guid id, [FromBody] UpdateProductDto input)
        {
            return await _productAppService.UpdateAsync(id, input);
        }

        /// <summary>
        /// Delete product
        /// </summary>
        [HttpDelete("{id}")]
        public async Task DeleteAsync(Guid id)
        {
            await _productAppService.DeleteAsync(id);
        }

        /// <summary>
        /// Activate product
        /// </summary>
        [HttpPost("{id}/activate")]
        public async Task<ProductDto> ActivateAsync(Guid id)
        {
            return await _productAppService.ActivateAsync(id);
        }

        /// <summary>
        /// Deactivate product
        /// </summary>
        [HttpPost("{id}/deactivate")]
        public async Task<ProductDto> DeactivateAsync(Guid id)
        {
            return await _productAppService.DeactivateAsync(id);
        }

        /// <summary>
        /// Get product cost history (o anki şubede, bkz. REST-201)
        /// </summary>
        [HttpGet("{id}/cost-history")]
        public async Task<List<ProductCostSnapshotDto>> GetCostHistoryAsync(Guid id, [FromQuery] DateTime? fromDate = null, [FromQuery] DateTime? toDate = null)
        {
            return await _productAppService.GetCostHistoryAsync(id, fromDate, toDate);
        }
    }
}
