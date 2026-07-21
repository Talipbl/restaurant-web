using Microsoft.AspNetCore.Authorization;
using Restaurant.Products.Dtos;
using Restaurant.Products.Entities;
using Restaurant.Shared.Data;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Volo.Abp;
using Volo.Abp.Application.Dtos;
using Volo.Abp.Domain.Repositories;
using Restaurant.Products.Permissions;

namespace Restaurant.Products.Services
{
    public class ProductsAppService : AppService, IProductsAppService
    {
        private readonly IRepository<Product, Guid> _productRepository;
        private readonly IRepository<ProductCategory, Guid> _categoryRepository;
        private readonly ProductManager _productManager;
        private readonly ICurrentOrganizationUnit _currentOu;

        public ProductsAppService(
            IRepository<Product, Guid> productRepository,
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
            var query = await _productRepository.GetQueryableAsync();

            // Filters
            if (input.CategoryId.HasValue)
            {
                query = query.Where(p => p.CategoryId == input.CategoryId.Value);
            }

            if (input.IsActive.HasValue)
            {
                query = query.Where(p => p.IsActive == input.IsActive.Value);
            }

            if (input.IsAvailableInMenu.HasValue)
            {
                query = query.Where(p => p.IsAvailableInMenu == input.IsAvailableInMenu.Value);
            }

            if (!string.IsNullOrWhiteSpace(input.Filter))
            {
                query = query.Where(p =>
                    p.Name.Contains(input.Filter) ||
                    p.Code.Contains(input.Filter));
            }

            // Count
            var totalCount = query.Count();

            // Sorting
            if (!string.IsNullOrWhiteSpace(input.Sorting))
            {
                query = input.Sorting switch
                {
                    "Name" => query.OrderBy(p => p.Name),
                    "Name DESC" => query.OrderByDescending(p => p.Name),
                    "Price" => query.OrderBy(p => p.Price),
                    "Price DESC" => query.OrderByDescending(p => p.Price),
                    _ => query.OrderBy(p => p.DisplayOrder).ThenBy(p => p.Name)
                };
            }
            else
            {
                query = query.OrderBy(p => p.DisplayOrder).ThenBy(p => p.Name);
            }

            // Paging
            query = query.Skip(input.SkipCount).Take(input.MaxResultCount);

            var products = query.ToList();

            var dtos = new List<ProductDto>();
            foreach (var product in products)
            {
                dtos.Add(await MapToProductDtoAsync(product));
            }

            return new PagedResultDto<ProductDto>(totalCount, dtos);
        }

        public async Task<List<ProductLookupDto>> GetLookupAsync()
        {
            var query = await _productRepository.GetQueryableAsync();
            var products = query
                .Where(p => p.IsActive)
                .OrderBy(p => p.Name)
                .ToList();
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
            {
                product.HideFromMenu();
            }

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
                    throw new BusinessException(
                        code: "Product:CategoryNotFound",
                        message: "Active category not found"
                    );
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
