using Restaurant.Products.Dtos;
using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Volo.Abp.Application.Services;

namespace Restaurant.Products.Services
{
    /// <summary>
    /// bkz. REST-182 - bir ürüne birden fazla varyant (boy/porsiyon) eklemek ve bunları
    /// varyantId üzerinden (varsayılan varyanta çözümleme OLMADAN) yönetmek için. Varsayılan
    /// varyant için mevcut Products/ProductAvailability akışları DEĞİŞMEDEN kullanılmaya devam eder.
    /// </summary>
    public interface IProductVariantsAppService : IApplicationService
    {
        Task<List<ProductVariantDto>> GetListAsync(Guid productId);

        Task<ProductVariantDto> CreateAsync(Guid productId, CreateProductVariantDto input);

        Task<ProductVariantDto> UpdateAsync(Guid id, UpdateProductVariantDto input);

        /// <summary>Son kalan varyant silinemez (bkz. ProductManager.EnsureVariantIsNotLastAsync).</summary>
        Task DeleteAsync(Guid id);

        Task<ProductVariantDto> ActivateAsync(Guid id);

        Task<ProductVariantDto> DeactivateAsync(Guid id);

        Task<List<Guid>> GetOrganizationUnitIdsAsync(Guid id);

        Task SetOrganizationUnitsAsync(Guid id, List<Guid> organizationUnitIds);

        Task<List<ProductCostSnapshotDto>> GetCostHistoryAsync(Guid id, DateTime? fromDate = null, DateTime? toDate = null);

        /// <summary>bkz. REST-180 - bir varyantın tanımlı TÜM şube+kanal fiyat override'ları.</summary>
        Task<List<ProductVariantPriceDto>> GetPricesAsync(Guid id);

        /// <summary>Upsert - aynı şube+kanal anahtarıyla ikinci çağrı var olan fiyatı günceller.</summary>
        Task<ProductVariantPriceDto> SetPriceAsync(Guid id, CreateOrUpdateProductVariantPriceDto input);

        /// <summary>Override'ı kaldırır - fallback zincirinde bir alt katmana düşülür.</summary>
        Task DeletePriceAsync(Guid priceId);

        /// <summary>bkz. REST-184 - bir kombo/set menü varyantının (StockMode=Composite) TÜM bileşenleri ve seçilen şubedeki maliyetleri.</summary>
        Task<List<ProductComponentDto>> GetComponentsAsync(Guid compositeVariantId, Guid? organizationUnitId = null);

        /// <summary>Tam replace - TAM liste gönderilir, gönderilmeyen bileşenler kaldırılır (Recipe.SetOrganizationUnits İLE AYNI desen). Dairesel/aşırı derin referans reddedilir.</summary>
        Task<List<ProductComponentDto>> SetComponentsAsync(Guid compositeVariantId, List<SetProductComponentDto> components);
    }
}
