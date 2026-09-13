using Microsoft.AspNetCore.Mvc;
using Restaurant.Products.Dtos;
using Restaurant.Products.Services;
using System.Threading.Tasks;
using Volo.Abp;
using Volo.Abp.AspNetCore.Mvc;

namespace Restaurant.Products.Controllers
{
    /// <summary>
    /// Ürün modülü ayarlarının YÖNETİMİ — yalnız bulut host'unda yayınlanır (bkz. REST-325).
    /// Okuma yüzeyi <see cref="ProductSettingsController"/>'dadır.
    /// </summary>
    [Area(ProductRemoteServiceConsts.ModuleName)]
    [RemoteService(Name = ProductRemoteServiceConsts.RemoteServiceName)]
    [Route("api/products/settings")]
    public class ProductSettingsAdminController : AbpControllerBase
    {
        private readonly IProductSettingsAppService _productSettingsAppService;

        public ProductSettingsAdminController(IProductSettingsAppService productSettingsAppService)
        {
            _productSettingsAppService = productSettingsAppService;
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
