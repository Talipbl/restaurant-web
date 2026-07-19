using Microsoft.AspNetCore.Authorization;
using Restaurant.Products.Dtos;
using Restaurant.Products.Entities;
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
        private readonly IRepository<ProductCategory, Guid> _categoryRepository;

        public ProductCategoryAppService(IRepository<ProductCategory, Guid> categoryRepository)
        {
            _categoryRepository = categoryRepository;
        }

        public async Task<ProductCategoryDto> GetAsync(Guid id)
        {
            var category = await _categoryRepository.GetAsync(id);
            return await MapToCategoryDtoAsync(category);
        }

        public async Task<PagedResultDto<ProductCategoryDto>> GetListAsync(GetProductCategoryListInput input)
        {
            var query = await _categoryRepository.GetQueryableAsync();

            // Filters
            if (input.ParentCategoryId.HasValue)
            {
                query = query.Where(c => c.ParentCategoryId == input.ParentCategoryId.Value);
            }

            if (input.IsActive.HasValue)
            {
                query = query.Where(c => c.IsActive == input.IsActive.Value);
            }

            if (!string.IsNullOrWhiteSpace(input.Filter))
            {
                query = query.Where(c => c.Name.Contains(input.Filter) || c.Code.Contains(input.Filter));
            }

            // Count
            var totalCount = query.Count();

            // Sorting
            query = query.OrderBy(c => c.DisplayOrder).ThenBy(c => c.Name);

            // Paging
            query = query.Skip(input.SkipCount).Take(input.MaxResultCount);

            var categories = query.ToList();

            var dtos = new List<ProductCategoryDto>();
            foreach (var category in categories)
            {
                dtos.Add(await MapToCategoryDtoAsync(category));
            }

            return new PagedResultDto<ProductCategoryDto>(totalCount, dtos);
        }

        public async Task<List<ProductCategoryLookupDto>> GetLookupAsync()
        {
            var categories = (await _categoryRepository.GetQueryableAsync())
                .Where(c => c.IsActive)
                .OrderBy(c => c.Name)
                .ToList();

            return ObjectMapper.Map<List<ProductCategory>, List<ProductCategoryLookupDto>>(categories);
        }

        [Authorize(Policy = ProductCategories.Create)]
        public async Task<ProductCategoryDto> CreateAsync(CreateProductCategoryDto input)
        {
            // Code unique kontrolü
            if (await _categoryRepository.AnyAsync(c => c.Code == input.Code))
            {
                throw new BusinessException(
                    code: "Product:DuplicateCategoryCode",
                    message: $"Category with code '{input.Code}' already exists"
                );
            }

            // Parent category kontrolü
            if (input.ParentCategoryId.HasValue)
            {
                var parentExists = await _categoryRepository.AnyAsync(c => c.Id == input.ParentCategoryId.Value);
                if (!parentExists)
                {
                    throw new BusinessException(
                        code: "Product:ParentCategoryNotFound",
                        message: "Parent category not found"
                    );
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
                    throw new BusinessException(
                        code: "Product:SelfReferencingCategory",
                        message: "Category cannot be its own parent"
                    );
                }

                var parentExists = await _categoryRepository.AnyAsync(c => c.Id == input.ParentCategoryId.Value);
                if (!parentExists)
                {
                    throw new BusinessException(
                        code: "Product:ParentCategoryNotFound",
                        message: "Parent category not found"
                    );
                }
            }

            category.SetName(input.Name);
            category.SetDescription(input.Description);
            category.SetParentCategory(input.ParentCategoryId);
            category.SetIconUrl(input.IconUrl);
            category.SetColorCode(input.ColorCode);
            category.SetDisplayOrder(input.DisplayOrder);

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
                throw new BusinessException(
                    code: "Product:CategoryHasChildren",
                    message: "Cannot delete category with child categories"
                );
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
