using Microsoft.AspNetCore.Authorization;
using Restaurant.Products.Dtos;
using Restaurant.Products.Entities;
using Restaurant.Products.Permissions;
using Restaurant.Products.Repositories;
using Restaurant.Shared.Data;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Volo.Abp;
using Volo.Abp.Application.Dtos;
using Volo.Abp.Domain.Repositories;

namespace Restaurant.Products.Services
{
    public class ProductsAppService : AppService, IProductsAppService
    {
        private readonly IProductRepository _productRepository;
        private readonly IRepository<ProductCategory, Guid> _categoryRepository;
        private readonly ProductManager _productManager;
        private readonly ICurrentOrganizationUnit _currentOu;

        public ProductsAppService(
            IProductRepository productRepository,
            IRepository<ProductCategory, Guid> categoryRepository,
            ProductManager productManager,
            ICurrentOrganizationUnit currentOu)
        {
            _productRepository = productRepository;
            _categoryRepository = categoryRepository;
            _productManager = productManager;
            _currentOu = currentOu;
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
            // ProductManager ile oluştur (validation dahil)
            var product = await _productManager.CreateProductAsync(
                input.Name,
                input.Code,
                input.CategoryId,
                input.Price,
                input.Unit,
                input.Currency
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

            // Kar marjı doğrulaması dahil fiyat güncellemesi
            _productManager.SetProductPrice(product, input.Price);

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

            return dto;
        }
    }
}
