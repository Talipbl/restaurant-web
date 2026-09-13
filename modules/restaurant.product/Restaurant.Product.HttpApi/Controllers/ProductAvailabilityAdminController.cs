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
    /// Ürünlerin şube bazlı satışa açılma/kapatılma YÖNETİMİ — yalnız bulut host'unda yayınlanır
    /// (bkz. REST-325). POS'un okuma yüzeyi <see cref="ProductAvailabilityController"/>'dadır.
    ///
    /// <para>
    /// Toplu sorgulama ucu (<c>POST api/products/availability/organization-unit-ids</c>) burada
    /// kalır: fiilen bir okuma olsa da yalnız merkezî liste ekranlarının N+1 sorgudan kaçınmak
    /// için kullandığı bir yardımcıdır ve şube kutusunda karşılığı yoktur (kutu tek şubedir).
    /// </para>
    /// </summary>
    [Area(ProductRemoteServiceConsts.ModuleName)]
    [RemoteService(Name = ProductRemoteServiceConsts.RemoteServiceName)]
    [Route("api/products/{productId}/organization-units")]
    public class ProductAvailabilityAdminController : AbpControllerBase
    {
        private readonly IProductAvailabilityAppService _productAvailabilityAppService;

        public ProductAvailabilityAdminController(IProductAvailabilityAppService productAvailabilityAppService)
        {
            _productAvailabilityAppService = productAvailabilityAppService;
        }

        /// <summary>
        /// Ürünün açık olduğu şube listesini verilen listeyle birebir eşleşecek şekilde günceller.
        /// </summary>
        [HttpPut]
        public async Task SetOrganizationUnitsAsync(Guid productId, [FromBody] List<Guid> organizationUnitIds)
        {
            await _productAvailabilityAppService.SetOrganizationUnitsAsync(productId, organizationUnitIds);
        }

        /// <summary>
        /// Verilen ürünlerin her biri için açık olduğu şube ID'lerini toplu getirir (liste ekranlarında N+1 sorgudan kaçınmak için).
        /// </summary>
        [HttpPost("~/api/products/availability/organization-unit-ids")]
        public async Task<Dictionary<Guid, List<Guid>>> GetOrganizationUnitIdsByProductIdsAsync([FromBody] List<Guid> productIds)
        {
            return await _productAvailabilityAppService.GetOrganizationUnitIdsByProductIdsAsync(productIds);
        }

        /// <summary>
        /// Ürünü belirtilen şubede satışa açar.
        /// </summary>
        [HttpPost("{organizationUnitId}")]
        public async Task EnableAsync(Guid productId, Guid organizationUnitId)
        {
            await _productAvailabilityAppService.EnableAsync(productId, organizationUnitId);
        }

        /// <summary>
        /// Ürünü belirtilen şubede satıştan kaldırır.
        /// </summary>
        [HttpDelete("{organizationUnitId}")]
        public async Task DisableAsync(Guid productId, Guid organizationUnitId)
        {
            await _productAvailabilityAppService.DisableAsync(productId, organizationUnitId);
        }
    }
}
