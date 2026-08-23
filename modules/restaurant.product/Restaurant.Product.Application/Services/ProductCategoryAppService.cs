using Microsoft.AspNetCore.Authorization;
using Restaurant.Products.Dtos;
using Restaurant.Products.Entities;
using Restaurant.Products.Repositories;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Volo.Abp;
using Volo.Abp.Application.Dtos;
using Volo.Abp.Application.Services;
using Volo.Abp.Domain.Repositories;
using static Restaurant.Products.Permissions.ProductPermissions;

namespace Restaurant.Products.Services
{
    public class ProductCategoryAppService : AppService, IProductCategoryAppService
    {
        private readonly IProductCategoryRepository _categoryRepository;
        private readonly IRepository<ProductVariant, Guid> _productVariantRepository;
        private readonly IRepository<Product, Guid> _productRepository;

        public ProductCategoryAppService(
            IProductCategoryRepository categoryRepository,
            IRepository<ProductVariant, Guid> productVariantRepository,
            IRepository<Product, Guid> productRepository)
        {
            _categoryRepository = categoryRepository;
            _productVariantRepository = productVariantRepository;
            _productRepository = productRepository;
        }

        public async Task<ProductCategoryDto> GetAsync(Guid id)
        {
            var category = await _categoryRepository.GetAsync(id);
            return await MapToCategoryDtoAsync(category);
        }

        public async Task<PagedResultDto<ProductCategoryDto>> GetListAsync(GetProductCategoryListInput input)
        {
            var totalCount = await _categoryRepository.GetCountAsync(
                parentCategoryId: input.ParentCategoryId,
                isActive: input.IsActive,
                filter: input.Filter);

            var categories = await _categoryRepository.GetListAsync(
                parentCategoryId: input.ParentCategoryId,
                isActive: input.IsActive,
                filter: input.Filter,
                skipCount: input.SkipCount,
                maxResultCount: input.MaxResultCount);

            var dtos = new List<ProductCategoryDto>();
            foreach (var category in categories)
            {
                dtos.Add(await MapToCategoryDtoAsync(category));
            }

            return new PagedResultDto<ProductCategoryDto>(totalCount, dtos);
        }

        public async Task<List<ProductCategoryLookupDto>> GetLookupAsync()
        {
            var categories = await _categoryRepository.GetActiveListAsync();

            return ObjectMapper.Map<List<ProductCategory>, List<ProductCategoryLookupDto>>(categories);
        }

        [Authorize(Policy = ProductCategories.Create)]
        public async Task<ProductCategoryDto> CreateAsync(CreateProductCategoryDto input)
        {
            // Code unique kontrolü
            if (await _categoryRepository.AnyAsync(c => c.Code == input.Code))
            {
                throw new BusinessException(ProductErrorCodes.DuplicateCategoryCode)
                    .WithData("Code", input.Code);
            }

            // Parent category kontrolü
            if (input.ParentCategoryId.HasValue)
            {
                var parentExists = await _categoryRepository.AnyAsync(c => c.Id == input.ParentCategoryId.Value);
                if (!parentExists)
                {
                    throw new BusinessException(ProductErrorCodes.ParentCategoryNotFound);
                }
            }

            var category = new ProductCategory(
                GuidGenerator.Create(),
                input.Name,
                input.Code,
                input.ParentCategoryId
            );

            category.SetDescription(input.Description);
            category.SetIconUrl(input.IconUrl);
            category.SetColorCode(input.ColorCode);
            category.SetDisplayOrder(input.DisplayOrder);
            category.SetTaxRate(input.TaxRate);

            await _categoryRepository.InsertAsync(category);

            return await MapToCategoryDtoAsync(category);
        }

        [Authorize(Policy = ProductCategories.Update)]
        public async Task<ProductCategoryDto> UpdateAsync(Guid id, UpdateProductCategoryDto input)
        {
            var category = await _categoryRepository.GetAsync(id);

            // Parent category kontrolü
            if (input.ParentCategoryId.HasValue)
            {
                if (input.ParentCategoryId.Value == id)
                {
                    throw new BusinessException(ProductErrorCodes.SelfReferencingCategory);
                }

                var parentExists = await _categoryRepository.AnyAsync(c => c.Id == input.ParentCategoryId.Value);
                if (!parentExists)
                {
                    throw new BusinessException(ProductErrorCodes.ParentCategoryNotFound);
                }
            }

            category.SetName(input.Name);
            category.SetDescription(input.Description);
            category.SetParentCategory(input.ParentCategoryId);
            category.SetIconUrl(input.IconUrl);
            category.SetColorCode(input.ColorCode);
            category.SetDisplayOrder(input.DisplayOrder);
            category.SetTaxRate(input.TaxRate);

            await _categoryRepository.UpdateAsync(category);

            return await MapToCategoryDtoAsync(category);
        }

        [Authorize(Policy = ProductCategories.Delete)]
        public async Task DeleteAsync(Guid id)
        {
            // Alt kategoriler var mı kontrol
            var hasChildren = await _categoryRepository.AnyAsync(c => c.ParentCategoryId == id);
            if (hasChildren)
            {
                throw new BusinessException(ProductErrorCodes.CategoryHasChildren);
            }

            await _categoryRepository.DeleteAsync(id);
        }

        [Authorize(Policy = ProductCategories.Update)]
        public async Task<ProductCategoryDto> ActivateAsync(Guid id)
        {
            var category = await _categoryRepository.GetAsync(id);
            category.Activate();
            await _categoryRepository.UpdateAsync(category);

            return await MapToCategoryDtoAsync(category);
        }

        [Authorize(Policy = ProductCategories.Update)]
        public async Task<ProductCategoryDto> DeactivateAsync(Guid id)
        {
            var category = await _categoryRepository.GetAsync(id);
            category.Deactivate();
            await _categoryRepository.UpdateAsync(category);

            return await MapToCategoryDtoAsync(category);
        }

        /// <summary>bkz. REST-222 - DepartmentAppService.GetVariantDepartmentsAsync İLE AYNI desen. Category, Department'ın AKSİNE OU-scoped DEĞİL - IMultiOrganizationUnit filtresi devre dışı bırakılmasına gerek yok.</summary>
        public async Task<List<VariantCategoryDto>> GetVariantCategoriesAsync(List<Guid> productVariantIds)
        {
            var variants = await _productVariantRepository.GetListAsync(v => productVariantIds.Contains(v.Id));

            var productIds = variants.Select(v => v.ProductId).Distinct().ToList();
            var products = (await _productRepository.GetListAsync(p => productIds.Contains(p.Id)))
                .ToDictionary(p => p.Id);

            var categoryIds = products.Values.Select(p => p.CategoryId).Distinct().ToList();
            var categories = (await _categoryRepository.GetListAsync(c => categoryIds.Contains(c.Id)))
                .ToDictionary(c => c.Id);

            var result = new List<VariantCategoryDto>();
            foreach (var variant in variants)
            {
                if (!products.TryGetValue(variant.ProductId, out var product))
                {
                    continue;
                }

                categories.TryGetValue(product.CategoryId, out var category);

                result.Add(new VariantCategoryDto
                {
                    ProductVariantId = variant.Id,
                    CategoryId = product.CategoryId,
                    CategoryName = category?.Name ?? string.Empty
                });
            }

            return result;
        }

        private async Task<ProductCategoryDto> MapToCategoryDtoAsync(ProductCategory category)
        {
            var dto = ObjectMapper.Map<ProductCategory, ProductCategoryDto>(category);

            // Parent category name
            if (category.ParentCategoryId.HasValue)
            {
                var parent = await _categoryRepository.GetAsync(category.ParentCategoryId.Value);
                dto.ParentCategoryName = parent.Name;
            }

            return dto;
        }
    }
}
