using Microsoft.AspNetCore.Mvc;
using Restaurant.Products.Dtos;
using Restaurant.Products.Services;
using System.Threading.Tasks;
using Volo.Abp;
using Volo.Abp.AspNetCore.Mvc;

namespace Restaurant.Products.Controllers
{
    /// <summary>
    /// Ürün modülü ayarlarının POS yüzeyi (yalnız okuma). Güncelleme
    /// <c>ProductSettingsAdminController</c>'dadır (bkz. REST-325).
    ///
    /// <para>
    /// Ayarın kutuda yazılabilir olması, bulutta yönetilen bir davranış ayarının şubede sessizce
    /// çatallanması demekti: yazma buluta hiç gitmiyor, üstelik ayarı kutuya indiren sürekli bir
    /// kanal da yok (ayarlar yalnız başlangıç paketinde taşınıyor - bkz. REST-326).
    /// </para>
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
    }
}
