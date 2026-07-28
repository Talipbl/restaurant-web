using Microsoft.AspNetCore.Mvc;
using Restaurant.Products.Dtos;
using Restaurant.Products.Services;
using System.Threading.Tasks;
using Volo.Abp;
using Volo.Abp.AspNetCore.Mvc;

namespace Restaurant.Products.Controllers
{
    [Area(ProductRemoteServiceConsts.ModuleName)]
    [RemoteService(Name = ProductRemoteServiceConsts.RemoteServiceName)]
    [Route("api/products/settings")]
    public class ProductSettingsController : AbpControllerBase
    {
        private readonly IProductSettingsAppService _productSettingsAppService;

        public ProductSettingsController(IProductSettingsAppService productSettingsAppService)
        {
            _productSettingsAppService = productSettingsAppService;
        }

        /// <summary>
        /// Get current product settings
        /// </summary>
        [HttpGet]
        public async Task<ProductSettingsDto> GetAsync()
        {
            return await _productSettingsAppService.GetAsync();
        }

        /// <summary>
        /// Update product settings
        /// </summary>
        [HttpPut]
        public async Task UpdateAsync([FromBody] UpdateProductSettingsDto input)
        {
            await _productSettingsAppService.UpdateAsync(input);
        }
    }
}
