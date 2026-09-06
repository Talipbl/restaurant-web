using Microsoft.AspNetCore.Mvc;
using Restaurant.Products.Dtos;
using Restaurant.Products.Services;
using System.Threading.Tasks;
using Volo.Abp;
using Volo.Abp.AspNetCore.Mvc;

namespace Restaurant.Products.Controllers
{
    /// <summary>
    /// Ürün modülü ayarlarının yönetimini sağlayan HTTP uç noktaları.
    /// </summary>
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
        /// Geçerli ürün modülü ayarlarını getirir.
        /// </summary>
        [HttpGet]
        public async Task<ProductSettingsDto> GetAsync()
        {
            return await _productSettingsAppService.GetAsync();
        }

        /// <summary>
        /// Ürün modülü ayarlarını günceller.
        /// </summary>
        [HttpPut]
        public async Task UpdateAsync([FromBody] UpdateProductSettingsDto input)
        {
            await _productSettingsAppService.UpdateAsync(input);
        }
    }
}
