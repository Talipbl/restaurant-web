using Restaurant.Products.Dtos;
using Restaurant.Products.Services;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace Restaurant.Shared.Tests.Fakes
{
    /// <summary>bkz. REST-222 - FakeDepartmentAppService İLE AYNI desen/gerekçe. Yalnızca GetComponentsAsync (kombo bileşen dağılımı) anlamlıdır.</summary>
    public class FakeProductVariantsAppService : IProductVariantsAppService
    {
        private readonly Dictionary<Guid, List<ProductComponentDto>> _componentsByCompositeVariant = new();

        public void SetComponents(Guid compositeVariantId, List<ProductComponentDto> components)
        {
            _componentsByCompositeVariant[compositeVariantId] = components;
        }

        public Task<List<ProductComponentDto>> GetComponentsAsync(Guid compositeVariantId, Guid? organizationUnitId = null)
        {
            return Task.FromResult(_componentsByCompositeVariant.TryGetValue(compositeVariantId, out var components)
                ? components
                : new List<ProductComponentDto>());
        }

        public Task<List<ProductVariantDto>> GetListAsync(Guid productId) => throw new NotImplementedException();

        public Task<ProductVariantDto> CreateAsync(Guid productId, CreateProductVariantDto input) => throw new NotImplementedException();

        public Task<ProductVariantDto> UpdateAsync(Guid id, UpdateProductVariantDto input) => throw new NotImplementedException();

        public Task DeleteAsync(Guid id) => throw new NotImplementedException();

        public Task<ProductVariantDto> ActivateAsync(Guid id) => throw new NotImplementedException();

        public Task<ProductVariantDto> DeactivateAsync(Guid id) => throw new NotImplementedException();

        public Task<List<Guid>> GetOrganizationUnitIdsAsync(Guid id) => throw new NotImplementedException();

        public Task SetOrganizationUnitsAsync(Guid id, List<Guid> organizationUnitIds) => throw new NotImplementedException();

        public Task<List<ProductCostSnapshotDto>> GetCostHistoryAsync(Guid id, DateTime? fromDate = null, DateTime? toDate = null) =>
            throw new NotImplementedException();

        public Task<List<ProductVariantPriceDto>> GetPricesAsync(Guid id) => throw new NotImplementedException();

        public Task<ProductVariantPriceDto> SetPriceAsync(Guid id, CreateOrUpdateProductVariantPriceDto input) => throw new NotImplementedException();

        public Task DeletePriceAsync(Guid priceId) => throw new NotImplementedException();

        public Task<List<ProductComponentDto>> SetComponentsAsync(Guid compositeVariantId, List<SetProductComponentDto> components) =>
            throw new NotImplementedException();
    }
}
