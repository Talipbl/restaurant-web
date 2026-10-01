using Microsoft.AspNetCore.Mvc;
using Restaurant.Products.Services;
using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Volo.Abp;
using Volo.Abp.AspNetCore.Mvc;

namespace Restaurant.Products.Controllers
{
    /// <summary>
    /// Ürünün şube bazlı satışa açıklık durumunun POS yüzeyi (yalnız okuma). Açma, kapatma ve
    /// toplu sorgulama fiilleri <c>ProductAvailabilityAdminController</c>'dadır
    /// (bkz. REST-325): şube uygunluğu bulut otoritesindedir ve kutuya katalog snapshot'ıyla iner.
    /// </summary>
    [Area(ProductRemoteServiceConsts.ModuleName)]
    [RemoteService(Name = ProductRemoteServiceConsts.RemoteServiceName)]
    [Route("api/products/{productId}/organization-units")]
    public class ProductAvailabilityController : AbpControllerBase
    {
        private readonly IProductAvailabilityAppService _productAvailabilityAppService;

        public ProductAvailabilityController(IProductAvailabilityAppService productAvailabilityAppService)
        {
            _productAvailabilityAppService = productAvailabilityAppService;
        }

        /// <summary>
        /// Ürünün açık olduğu şube ID'lerini getirir.
        /// </summary>
        [HttpGet]
        public async Task<List<Guid>> GetOrganizationUnitIdsAsync(Guid productId)
        {
            return await _productAvailabilityAppService.GetOrganizationUnitIdsAsync(productId);
        }
    }
}
