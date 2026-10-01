using Restaurant.Products.Dtos;
using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Volo.Abp.Application.Services;

namespace Restaurant.Products.Services
{
    /// <summary>
    /// Bir ürüne birden fazla varyant (boy/porsiyon) eklemek ve bunları varyantId üzerinden yönetmek için kullanılır. 
    /// Varsayılan varyant için mevcut Products/ProductAvailability akışları DEĞİŞMEDEN kullanılmaya devam eder.
    /// </summary>
    public interface IProductVariantsAppService : IApplicationService
    {
        Task<List<ProductVariantDto>> GetListAsync(Guid productId);

        Task<ProductVariantDto> CreateAsync(Guid productId, CreateProductVariantDto input);

        Task<ProductVariantDto> UpdateAsync(Guid id, UpdateProductVariantDto input);

        Task DeleteAsync(Guid id);

        Task<ProductVariantDto> ActivateAsync(Guid id);

        Task<ProductVariantDto> DeactivateAsync(Guid id);

        Task<List<Guid>> GetOrganizationUnitIdsAsync(Guid id);

        Task SetOrganizationUnitsAsync(Guid id, List<Guid> organizationUnitIds);

        Task<List<ProductCostSnapshotDto>> GetCostHistoryAsync(Guid id, DateTime? fromDate = null, DateTime? toDate = null);

        /// <summary>Bir varyantın tanımlı tüm şube+kanal fiyat override'ları.</summary>
        Task<List<ProductVariantPriceDto>> GetPricesAsync(Guid id);

        Task<ProductVariantPriceDto> SetPriceAsync(Guid id, CreateOrUpdateProductVariantPriceDto input);

        Task DeletePriceAsync(Guid priceId);

        /// <summary>Bir kombo/set menü varyantının (StockMode=Composite) tüm bileşenleri ve seçilen şubedeki maliyetlerini döndürür.</summary>
        Task<List<ProductComponentDto>> GetComponentsAsync(Guid compositeVariantId, Guid? organizationUnitId = null);

        /// <summary>Tam liste gönderilir, gönderilmeyen bileşenler kaldırılır </summary>
        Task<List<ProductComponentDto>> SetComponentsAsync(Guid compositeVariantId, List<SetProductComponentDto> components);
    }
}
