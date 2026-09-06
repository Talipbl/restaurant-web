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
    /// Ürünlerin, varyantların, barkodların, fiyatlandırma ve kompozit bileşenlerinin yönetimini sağlayan HTTP uç noktaları.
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
        /// Yeni bir ürün oluşturur.
        /// </summary>
        [HttpPost]
        public async Task<ProductDto> CreateAsync([FromBody] CreateProductDto input)
        {
            return await _productAppService.CreateAsync(input);
        }

        /// <summary>
        /// Belirtilen kimliğe sahip ürünü günceller.
        /// </summary>
        [HttpPut("{id}")]
        public async Task<ProductDto> UpdateAsync(Guid id, [FromBody] UpdateProductDto input)
        {
            return await _productAppService.UpdateAsync(id, input);
        }

        /// <summary>
        /// Belirtilen kimliğe sahip ürünü siler.
        /// </summary>
        [HttpDelete("{id}")]
        public async Task DeleteAsync(Guid id)
        {
            await _productAppService.DeleteAsync(id);
        }

        /// <summary>
        /// Ürünü aktif duruma getirir.
        /// </summary>
        [HttpPost("{id}/activate")]
        public async Task<ProductDto> ActivateAsync(Guid id)
        {
            return await _productAppService.ActivateAsync(id);
        }

        /// <summary>
        /// Ürünü pasif duruma getirir.
        /// </summary>
        [HttpPost("{id}/deactivate")]
        public async Task<ProductDto> DeactivateAsync(Guid id)
        {
            return await _productAppService.DeactivateAsync(id);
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

        /// <summary>
        /// Belirtilen varyanta yeni bir barkod tanımlar.
        /// </summary>
        [HttpPost("variants/{id}/barcodes")]
        public async Task<ProductBarcodeDto> CreateVariantBarcodeAsync(Guid id, [FromBody] CreateOrUpdateProductBarcodeDto input)
        {
            return await _productBarcodesAppService.CreateAsync(id, input);
        }

        /// <summary>
        /// Belirtilen barkodun bilgilerini günceller.
        /// </summary>
        [HttpPut("barcodes/{barcodeId}")]
        public async Task<ProductBarcodeDto> UpdateVariantBarcodeAsync(Guid barcodeId, [FromBody] CreateOrUpdateProductBarcodeDto input)
        {
            return await _productBarcodesAppService.UpdateAsync(barcodeId, input);
        }

        /// <summary>
        /// Belirtilen barkodu siler.
        /// </summary>
        [HttpDelete("barcodes/{barcodeId}")]
        public async Task DeleteVariantBarcodeAsync(Guid barcodeId)
        {
            await _productBarcodesAppService.DeleteAsync(barcodeId);
        }

        /// <summary>
        /// Barkodu aktif duruma getirir.
        /// </summary>
        [HttpPost("barcodes/{barcodeId}/activate")]
        public async Task<ProductBarcodeDto> ActivateVariantBarcodeAsync(Guid barcodeId)
        {
            return await _productBarcodesAppService.ActivateAsync(barcodeId);
        }

        /// <summary>Pasif barkod satış aramasında dönmez; değeri başka bir varyantta yeniden kullanılabilir.</summary>
        [HttpPost("barcodes/{barcodeId}/deactivate")]
        public async Task<ProductBarcodeDto> DeactivateVariantBarcodeAsync(Guid barcodeId)
        {
            return await _productBarcodesAppService.DeactivateAsync(barcodeId);
        }

        /// <summary>bkz. REST-182 - bir ürünün tüm varyantlarını (varsayılan dahil) listeler</summary>
        [HttpGet("{productId}/variants")]
        public async Task<List<ProductVariantDto>> GetVariantListAsync(Guid productId)
        {
            return await _productVariantsAppService.GetListAsync(productId);
        }

        /// <summary>bkz. REST-182 - var olan bir ürüne EK (varsayılan olmayan) bir varyant ekler</summary>
        [HttpPost("{productId}/variants")]
        public async Task<ProductVariantDto> CreateVariantAsync(Guid productId, [FromBody] CreateProductVariantDto input)
        {
            return await _productVariantsAppService.CreateAsync(productId, input);
        }

        /// <summary>
        /// Belirtilen varyantın bilgilerini günceller.
        /// </summary>
        [HttpPut("variants/{id}")]
        public async Task<ProductVariantDto> UpdateVariantAsync(Guid id, [FromBody] UpdateProductVariantDto input)
        {
            return await _productVariantsAppService.UpdateAsync(id, input);
        }

        /// <summary>Son kalan varyant silinemez (bkz. ProductManager.EnsureVariantIsNotLastAsync)</summary>
        [HttpDelete("variants/{id}")]
        public async Task DeleteVariantAsync(Guid id)
        {
            await _productVariantsAppService.DeleteAsync(id);
        }

        /// <summary>
        /// Varyantı aktif duruma getirir.
        /// </summary>
        [HttpPost("variants/{id}/activate")]
        public async Task<ProductVariantDto> ActivateVariantAsync(Guid id)
        {
            return await _productVariantsAppService.ActivateAsync(id);
        }

        /// <summary>
        /// Varyantı pasif duruma getirir.
        /// </summary>
        [HttpPost("variants/{id}/deactivate")]
        public async Task<ProductVariantDto> DeactivateVariantAsync(Guid id)
        {
            return await _productVariantsAppService.DeactivateAsync(id);
        }

        /// <summary>Varyantın açık olduğu şube ID'lerini getirir (varsayılan varyanta çözümleme olmadan, doğrudan variantId ile)</summary>
        [HttpGet("variants/{id}/branches")]
        public async Task<List<Guid>> GetVariantOrganizationUnitIdsAsync(Guid id)
        {
            return await _productVariantsAppService.GetOrganizationUnitIdsAsync(id);
        }

        /// <summary>
        /// Varyantın açık olduğu şube listesini verilen listeyle birebir eşleşecek şekilde günceller.
        /// </summary>
        [HttpPut("variants/{id}/branches")]
        public async Task SetVariantOrganizationUnitsAsync(Guid id, [FromBody] List<Guid> organizationUnitIds)
        {
            await _productVariantsAppService.SetOrganizationUnitsAsync(id, organizationUnitIds);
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

        /// <summary>Upsert - aynı şube+kanal anahtarıyla ikinci çağrı var olan fiyatı günceller</summary>
        [HttpPost("variants/{id}/prices")]
        public async Task<ProductVariantPriceDto> SetVariantPriceAsync(Guid id, [FromBody] CreateOrUpdateProductVariantPriceDto input)
        {
            return await _productVariantsAppService.SetPriceAsync(id, input);
        }

        /// <summary>Override'ı kaldırır - fallback zincirinde bir alt katmana düşülür</summary>
        [HttpDelete("variants/prices/{priceId}")]
        public async Task DeleteVariantPriceAsync(Guid priceId)
        {
            await _productVariantsAppService.DeletePriceAsync(priceId);
        }

        /// <summary>bkz. REST-184 - kombo/set menü varyantının (StockMode=Composite) tüm bileşenleri</summary>
        [HttpGet("variants/{id}/components")]
        public async Task<List<ProductComponentDto>> GetVariantComponentsAsync(Guid id, [FromQuery] Guid? organizationUnitId = null)
        {
            return await _productVariantsAppService.GetComponentsAsync(id, organizationUnitId);
        }

        /// <summary>Tam replace - TAM liste gönderilir, gönderilmeyen bileşenler kaldırılır</summary>
        [HttpPut("variants/{id}/components")]
        public async Task<List<ProductComponentDto>> SetVariantComponentsAsync(Guid id, [FromBody] List<SetProductComponentDto> components)
        {
            return await _productVariantsAppService.SetComponentsAsync(id, components);
        }

        /// <summary>bkz. REST-183 - ürüne atanmış modifier grubu ID'leri</summary>
        [HttpGet("{id}/modifier-groups")]
        public async Task<List<Guid>> GetModifierGroupIdsAsync(Guid id)
        {
            return await _productAppService.GetModifierGroupIdsAsync(id);
        }

        /// <summary>Diff-based set - gönderilen liste dışında kalan atamalar kaldırılır</summary>
        [HttpPut("{id}/modifier-groups")]
        public async Task SetModifierGroupsAsync(Guid id, [FromBody] List<Guid> modifierGroupIds)
        {
            await _productAppService.SetModifierGroupsAsync(id, modifierGroupIds);
        }

        /// <summary>bkz. REST-183b - sipariş satırı eklerken kullanılan, ŞUBEYE göre çözümlenmiş modifier grupları.</summary>
        [HttpGet("{id}/modifier-groups-for-branch")]
        public async Task<List<ModifierGroupDto>> GetModifierGroupsForBranchAsync(Guid id, [FromQuery] Guid organizationUnitId)
        {
            return await _productAppService.GetModifierGroupsForBranchAsync(id, organizationUnitId);
        }
    }
}
