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
    /// Ürün, varyant, barkod, fiyat ve modifiye atamalarının POS yüzeyi (yalnız okuma).
    /// Yönetim fiilleri <c>ProductAdminController</c>'dadır ve yalnız bulut host'unda
    /// yayınlanır (bkz. REST-325).
    ///
    /// <para>
    /// Katalog bulut otoritesindedir ve kutuya <c>CatalogSyncWorker</c> ile iner. Kutuda yapılan
    /// bir katalog yazması buluta HİÇ gitmez (bu uçların hiçbiri <c>[SyncCommand]</c> taşımaz) ve
    /// bir sonraki snapshot'ta ezilir; bu yüzden kutuda yalnız okuma yayınlanır.
    /// </para>
    /// </summary>
    [Area(ProductRemoteServiceConsts.ModuleName)]
    [RemoteService(Name = ProductRemoteServiceConsts.RemoteServiceName)]
    [Route("api/products")]
    public class ProductController : AbpControllerBase
    {
        private readonly IProductsAppService _productAppService;
        private readonly IProductAvailabilityAppService _productAvailabilityAppService;
        private readonly IProductVariantsAppService _productVariantsAppService;
        private readonly IProductBarcodesAppService _productBarcodesAppService;

        public ProductController(
            IProductsAppService productAppService,
            IProductAvailabilityAppService productAvailabilityAppService,
            IProductVariantsAppService productVariantsAppService,
            IProductBarcodesAppService productBarcodesAppService)
        {
            _productAppService = productAppService;
            _productAvailabilityAppService = productAvailabilityAppService;
            _productVariantsAppService = productVariantsAppService;
            _productBarcodesAppService = productBarcodesAppService;
        }

        /// <summary>
        /// Belirtilen kimliğe sahip ürünün detaylarını getirir.
        /// </summary>
        [HttpGet("{id}")]
        public async Task<ProductDto> GetAsync(Guid id)
        {
            return await _productAppService.GetAsync(id);
        }

        /// <summary>
        /// Filtreleme ve sayfalama kriterlerine göre ürün listesini getirir.
        /// </summary>
        [HttpGet]
        public async Task<PagedResultDto<ProductDto>> GetListAsync(GetProductListInput input)
        {
            return await _productAppService.GetListAsync(input);
        }

        /// <summary>
        /// Açılır seçim listeleri (lookup/dropdown) için ürün listesini getirir.
        /// </summary>
        [HttpGet("lookup")]
        public async Task<List<ProductLookupDto>> GetLookupAsync()
        {
            return await _productAppService.GetLookupAsync();
        }

        /// <summary>
        /// Belirtilen şubede satışa açık olan ürünlerin listesini getirir.
        /// </summary>
        [HttpGet("available/{organizationUnitId}")]
        public async Task<PagedResultDto<ProductLookupDto>> GetAvailableProductsAsync(Guid organizationUnitId, [FromQuery] GetProductListInput input)
        {
            return await _productAvailabilityAppService.GetAvailableProductsAsync(organizationUnitId, input);
        }

        /// <summary>
        /// Ürünün belirtilen tarih aralığında ve aktif şubedeki maliyet geçmişini getirir (bkz. REST-201).
        /// </summary>
        [HttpGet("{id}/cost-history")]
        public async Task<List<ProductCostSnapshotDto>> GetCostHistoryAsync(Guid id, [FromQuery] DateTime? fromDate = null, [FromQuery] DateTime? toDate = null)
        {
            return await _productAppService.GetCostHistoryAsync(id, fromDate, toDate);
        }

        /// <summary>
        /// bkz. REST-282 - okutulan/yazılan barkoddan satılabilir varyantı çözer. Barkod
        /// bulunamazsa ProductVariant.Code'a düşülür; hiçbiri tutmazsa 204 döner (bulunamayan
        /// barkod bir HATA DEĞİLDİR, POS kendi mesajını gösterir).
        /// </summary>
        [HttpGet("barcodes/lookup")]
        public async Task<ActionResult<BarcodeLookupResultDto>> LookupBarcodeAsync([FromQuery] string value)
        {
            var result = await _productBarcodesAppService.LookupAsync(value);
            return result == null ? NoContent() : Ok(result);
        }

        /// <summary>bkz. REST-282 - bir varyantın tüm barkodları (asıl barkod başta).</summary>
        [HttpGet("variants/{id}/barcodes")]
        public async Task<List<ProductBarcodeDto>> GetVariantBarcodesAsync(Guid id)
        {
            return await _productBarcodesAppService.GetListAsync(id);
        }

        /// <summary>bkz. REST-182 - bir ürünün tüm varyantlarını (varsayılan dahil) listeler</summary>
        [HttpGet("{productId}/variants")]
        public async Task<List<ProductVariantDto>> GetVariantListAsync(Guid productId)
        {
            return await _productVariantsAppService.GetListAsync(productId);
        }

        /// <summary>Varyantın açık olduğu şube ID'lerini getirir (varsayılan varyanta çözümleme olmadan, doğrudan variantId ile)</summary>
        [HttpGet("variants/{id}/branches")]
        public async Task<List<Guid>> GetVariantOrganizationUnitIdsAsync(Guid id)
        {
            return await _productVariantsAppService.GetOrganizationUnitIdsAsync(id);
        }

        /// <summary>Varyantın (o anki şubede) maliyet geçmişi - bkz. REST-201</summary>
        [HttpGet("variants/{id}/cost-history")]
        public async Task<List<ProductCostSnapshotDto>> GetVariantCostHistoryAsync(Guid id, [FromQuery] DateTime? fromDate = null, [FromQuery] DateTime? toDate = null)
        {
            return await _productVariantsAppService.GetCostHistoryAsync(id, fromDate, toDate);
        }

        /// <summary>bkz. REST-180 - varyantın tanımlı tüm şube+kanal fiyat override'ları</summary>
        [HttpGet("variants/{id}/prices")]
        public async Task<List<ProductVariantPriceDto>> GetVariantPricesAsync(Guid id)
        {
            return await _productVariantsAppService.GetPricesAsync(id);
        }

        /// <summary>bkz. REST-184 - kombo/set menü varyantının (StockMode=Composite) tüm bileşenleri</summary>
        [HttpGet("variants/{id}/components")]
        public async Task<List<ProductComponentDto>> GetVariantComponentsAsync(Guid id, [FromQuery] Guid? organizationUnitId = null)
        {
            return await _productVariantsAppService.GetComponentsAsync(id, organizationUnitId);
        }

        /// <summary>bkz. REST-183 - ürüne atanmış modifier grubu ID'leri</summary>
        [HttpGet("{id}/modifier-groups")]
        public async Task<List<Guid>> GetModifierGroupIdsAsync(Guid id)
        {
            return await _productAppService.GetModifierGroupIdsAsync(id);
        }

        /// <summary>bkz. REST-183b - sipariş satırı eklerken kullanılan, ŞUBEYE göre çözümlenmiş modifier grupları.</summary>
        [HttpGet("{id}/modifier-groups-for-branch")]
        public async Task<List<ModifierGroupDto>> GetModifierGroupsForBranchAsync(Guid id, [FromQuery] Guid organizationUnitId)
        {
            return await _productAppService.GetModifierGroupsForBranchAsync(id, organizationUnitId);
        }
    }
}
