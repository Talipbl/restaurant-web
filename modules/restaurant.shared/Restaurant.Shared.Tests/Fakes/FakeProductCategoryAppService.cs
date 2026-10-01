using Restaurant.Products.Dtos;
using Restaurant.Products.Services;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Volo.Abp.Application.Dtos;

namespace Restaurant.Shared.Tests.Fakes
{
    /// <summary>bkz. REST-222 - FakeDepartmentAppService İLE AYNI desen/gerekçe: SharedTestsModule gerçek Product modülünü yüklemiyor.</summary>
    public class FakeProductCategoryAppService : IProductCategoryAppService
    {
        private readonly Dictionary<Guid, VariantCategoryDto> _categoriesByVariant = new();

        public void SetVariantCategory(Guid productVariantId, Guid categoryId, string categoryName)
        {
            _categoriesByVariant[productVariantId] = new VariantCategoryDto
            {
                ProductVariantId = productVariantId,
                CategoryId = categoryId,
                CategoryName = categoryName
            };
        }

        public Task<List<VariantCategoryDto>> GetVariantCategoriesAsync(List<Guid> productVariantIds)
        {
            var result = productVariantIds
                .Where(id => _categoriesByVariant.ContainsKey(id))
                .Select(id => _categoriesByVariant[id])
                .ToList();

            return Task.FromResult(result);
        }

        public Task<ProductCategoryDto> GetAsync(Guid id) => throw new NotImplementedException();

        public Task<PagedResultDto<ProductCategoryDto>> GetListAsync(GetProductCategoryListInput input) => throw new NotImplementedException();

        public Task<List<ProductCategoryLookupDto>> GetLookupAsync() => throw new NotImplementedException();

        public Task<ProductCategoryDto> CreateAsync(CreateProductCategoryDto input) => throw new NotImplementedException();

        public Task<ProductCategoryDto> UpdateAsync(Guid id, UpdateProductCategoryDto input) => throw new NotImplementedException();

        public Task DeleteAsync(Guid id) => throw new NotImplementedException();

        public Task<ProductCategoryDto> ActivateAsync(Guid id) => throw new NotImplementedException();

        public Task<ProductCategoryDto> DeactivateAsync(Guid id) => throw new NotImplementedException();
    }
}
