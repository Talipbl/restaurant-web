using Microsoft.AspNetCore.Mvc;
using Restaurant.Products.Dtos;
using Restaurant.Products.Services;
using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Volo.Abp;
using Volo.Abp.AspNetCore.Mvc;

namespace Restaurant.Products.Controllers
{
    /// <summary>
    /// Ürünlerin, varyantların, barkodların, fiyatlandırmanın ve kompozit bileşenlerin YÖNETİMİ —
    /// yalnız bulut host'unda yayınlanır (bkz. REST-325). POS'un okuma yüzeyi
    /// <see cref="ProductController"/>'dadır ve şube kutusunda da yayınlanır.
    ///
    /// <para>
    /// Route öneki bilinçli olarak aynıdır (<c>api/products</c>): istemci sözleşmesi değişmez,
    /// değişen yalnız hangi fiilin hangi assembly'de yayınlandığıdır. Şablon+fiil çiftleri
    /// çakışmadığı için iki controller aynı öneki paylaşabilir.
    /// </para>
    /// </summary>
    [Area(ProductRemoteServiceConsts.ModuleName)]
    [RemoteService(Name = ProductRemoteServiceConsts.RemoteServiceName)]
    [Route("api/products")]
    public class ProductAdminController : AbpControllerBase
    {
        private readonly IProductsAppService _productAppService;
        private readonly IProductVariantsAppService _productVariantsAppService;
        private readonly IProductBarcodesAppService _productBarcodesAppService;

        public ProductAdminController(
            IProductsAppService productAppService,
            IProductVariantsAppService productVariantsAppService,
            IProductBarcodesAppService productBarcodesAppService)
        {
            _productAppService = productAppService;
            _productVariantsAppService = productVariantsAppService;
            _productBarcodesAppService = productBarcodesAppService;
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

        /// <summary>
        /// Varyantın açık olduğu şube listesini verilen listeyle birebir eşleşecek şekilde günceller.
        /// </summary>
        [HttpPut("variants/{id}/branches")]
        public async Task SetVariantOrganizationUnitsAsync(Guid id, [FromBody] List<Guid> organizationUnitIds)
        {
            await _productVariantsAppService.SetOrganizationUnitsAsync(id, organizationUnitIds);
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

        /// <summary>Tam replace - TAM liste gönderilir, gönderilmeyen bileşenler kaldırılır</summary>
        [HttpPut("variants/{id}/components")]
        public async Task<List<ProductComponentDto>> SetVariantComponentsAsync(Guid id, [FromBody] List<SetProductComponentDto> components)
        {
            return await _productVariantsAppService.SetComponentsAsync(id, components);
        }

        /// <summary>Diff-based set - gönderilen liste dışında kalan atamalar kaldırılır</summary>
        [HttpPut("{id}/modifier-groups")]
        public async Task SetModifierGroupsAsync(Guid id, [FromBody] List<Guid> modifierGroupIds)
        {
            await _productAppService.SetModifierGroupsAsync(id, modifierGroupIds);
        }
    }
}
