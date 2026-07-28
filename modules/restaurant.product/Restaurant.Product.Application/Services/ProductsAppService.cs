using Microsoft.AspNetCore.Authorization;
using Restaurant.Products.Dtos;
using Restaurant.Products.Entities;
using Restaurant.Products.Permissions;
using Restaurant.Products.Repositories;
using Restaurant.Products.Settings;
using Restaurant.Recipes.Repositories;
using Restaurant.Shared.Data;
using Restaurant.Shared.Organizations;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Volo.Abp;
using Volo.Abp.Application.Dtos;
using Volo.Abp.Data;
using Volo.Abp.Domain.Repositories;
using Volo.Abp.Settings;

namespace Restaurant.Products.Services
{
    public class ProductsAppService : AppService, IProductsAppService
    {
        private readonly IProductRepository _productRepository;
        private readonly IRepository<ProductCategory, Guid> _categoryRepository;
        private readonly IRepository<ProductOrganizationUnit, Guid> _productOrganizationUnitRepository;
        private readonly ProductManager _productManager;
        private readonly ICurrentOrganizationUnit _currentOu;
        private readonly IDataFilter _dataFilter;
        private readonly IRecipeRepository _recipeRepository;

        public ProductsAppService(
            IProductRepository productRepository,
            IRepository<ProductCategory, Guid> categoryRepository,
            IRepository<ProductOrganizationUnit, Guid> productOrganizationUnitRepository,
            ProductManager productManager,
            ICurrentOrganizationUnit currentOu,
            IDataFilter dataFilter,
            IRecipeRepository recipeRepository)
        {
            _productRepository = productRepository;
            _categoryRepository = categoryRepository;
            _productOrganizationUnitRepository = productOrganizationUnitRepository;
            _productManager = productManager;
            _currentOu = currentOu;
            _dataFilter = dataFilter;
            _recipeRepository = recipeRepository;
        }

        public async Task<ProductDto> GetAsync(Guid id)
        {
            var product = await _productRepository.GetAsync(id);
            return await MapToProductDtoAsync(product);
        }

        public async Task<PagedResultDto<ProductDto>> GetListAsync(GetProductListInput input)
        {
            var totalCount = await _productRepository.GetCountAsync(
                categoryIds: input.CategoryIds,
                isActive: input.IsActive,
                isAvailableInMenu: input.IsAvailableInMenu,
                filter: input.Filter,
                organizationUnitId: _currentOu.Id);

            var products = await _productRepository.GetListAsync(
                categoryIds: input.CategoryIds,
                isActive: input.IsActive,
                isAvailableInMenu: input.IsAvailableInMenu,
                filter: input.Filter,
                organizationUnitId: _currentOu.Id,
                sorting: input.Sorting,
                skipCount: input.SkipCount,
                maxResultCount: input.MaxResultCount);

            var dtos = new List<ProductDto>();
            foreach (var product in products)
            {
                dtos.Add(await MapToProductDtoAsync(product));
            }

            return new PagedResultDto<ProductDto>(totalCount, dtos);
        }

        public async Task<List<ProductLookupDto>> GetLookupAsync()
        {
            var products = await _productRepository.GetActiveListAsync();
            return ObjectMapper.Map<List<Product>, List<ProductLookupDto>>(products);
        }

        [Authorize(Policy = ProductPermissions.Products.Create)]
        public async Task<ProductDto> CreateAsync(CreateProductDto input)
        {
            var currency = input.Currency ?? await SettingProvider.GetOrNullAsync(ProductSettings.DefaultCurrency) ?? "TRY";

            // ProductManager ile oluştur (validation dahil)
            var product = await _productManager.CreateProductAsync(
                input.Name,
                input.Code,
                input.CategoryId,
                input.Price,
                input.Unit,
                currency
            );

            product.SetDescription(input.Description);
            product.SetImageUrl(input.ImageUrl);
            product.SetDisplayOrder(input.DisplayOrder);

            if (!input.IsAvailableInMenu)
                product.HideFromMenu();

            await _productRepository.InsertAsync(product);

            // Şube seçilmemişse, oluşturan kullanıcının o anki şubesinde otomatik aç.
            var organizationUnitIds = input.OrganizationUnitIds != null && input.OrganizationUnitIds.Any()
                ? input.OrganizationUnitIds
                : (_currentOu.Id.HasValue ? new List<Guid> { _currentOu.Id.Value } : new List<Guid>());

            foreach (var organizationUnitId in organizationUnitIds)
            {
                await _productManager.EnableForOrganizationUnitAsync(product.Id, organizationUnitId);
            }

            return await MapToProductDtoAsync(product);
        }

        [Authorize(Policy = ProductPermissions.Products.Update)]
        public async Task<ProductDto> UpdateAsync(Guid id, UpdateProductDto input)
        {
            var product = await _productRepository.GetAsync(id);

            // Kategori kontrolü
            if (product.CategoryId != input.CategoryId)
            {
                var categoryExists = await _categoryRepository.AnyAsync(c => c.Id == input.CategoryId && c.IsActive);
                if (!categoryExists)
                {
                    throw new BusinessException(ProductErrorCodes.CategoryNotFound)
                        .WithData("CategoryId", input.CategoryId);
                }
                product.SetCategory(input.CategoryId);
            }

            // Temel bilgileri güncelle
            product.SetName(input.Name);
            product.SetDescription(input.Description);
            product.SetUnit(input.Unit);
            product.SetImageUrl(input.ImageUrl);
            product.SetDisplayOrder(input.DisplayOrder);

            // Kar marjı doğrulaması dahil fiyat güncellemesi (o anki şubenin maliyetine göre)
            await _productManager.SetProductPriceAsync(product, input.Price, _currentOu.Id);

            if (input.IsAvailableInMenu)
            {
                product.ShowInMenu();
            }
            else
            {
                product.HideFromMenu();
            }

            await _productRepository.UpdateAsync(product);

            return await MapToProductDtoAsync(product);
        }

        [Authorize(Policy = ProductPermissions.Products.Delete)]
        public async Task DeleteAsync(Guid id)
        {
            var activeRecipes = await _recipeRepository.GetListAsync(productId: id, isActive: true);

            if (activeRecipes.Count > 0)
            {
                throw new BusinessException(ProductErrorCodes.ProductHasActiveRecipe)
                    .WithData("ProductId", id)
                    .WithData("RecipeNames", string.Join(", ", activeRecipes.Select(r => r.Name ?? r.Id.ToString())));
            }

            await _productRepository.DeleteAsync(id);
        }

        [Authorize(Policy = ProductPermissions.Products.Update)]
        public async Task<ProductDto> ActivateAsync(Guid id)
        {
            var product = await _productRepository.GetAsync(id);
            product.Activate();
            await _productRepository.UpdateAsync(product);

            return await MapToProductDtoAsync(product);
        }

        [Authorize(Policy = ProductPermissions.Products.Update)]
        public async Task<ProductDto> DeactivateAsync(Guid id)
        {
            var product = await _productRepository.GetAsync(id);
            product.Deactivate();
            await _productRepository.UpdateAsync(product);

            return await MapToProductDtoAsync(product);
        }

        private async Task<ProductDto> MapToProductDtoAsync(Product product)
        {
            var dto = ObjectMapper.Map<Product, ProductDto>(product);

            // Category name (cross-module data)
            var category = await _categoryRepository.GetAsync(product.CategoryId);
            dto.CategoryName = category.Name;

            // Maliyet o anki (ambient) şubenin ProductOrganizationUnit kaydından geliyor - tek bir
            // tenant geneli maliyet artık yok (bkz. Recipe modülü, Ingredient.UnitCost).
            if (_currentOu.Id.HasValue)
            {
                using (_dataFilter.Disable<IMultiOrganizationUnit>())
                {
                    var link = await _productOrganizationUnitRepository.FirstOrDefaultAsync(
                        x => x.ProductId == product.Id && x.OrganizationUnitId == _currentOu.Id.Value);

                    ApplyCost(dto, product.Price, link?.Cost);
                }
            }

            return dto;
        }

        private static void ApplyCost(ProductDto dto, decimal price, decimal? cost)
        {
            dto.Cost = cost;

            if (cost.HasValue && cost.Value > 0)
            {
                dto.ProfitMargin = ((price - cost.Value) / cost.Value) * 100;
                dto.ProfitAmount = price - cost.Value;
            }
        }
    }
}
