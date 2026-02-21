using Restaurant.Product.DTOs;
using Restaurant.Product.Entities;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Volo.Abp.Application.Dtos;
using Volo.Abp.Application.Services;
using Volo.Abp.Domain.Repositories;

namespace Restaurant.Product.Services
{
    public class ProductsAppService : AppService, IProductsAppService
    {
        private readonly IRepository<Entities.Product, Guid> _productRepository;
        private readonly IRepository<ProductCategory, Guid> _categoryRepository;
        private readonly ProductManager _productManager;

        public ProductsAppService(
            IRepository<Entities.Product, Guid> productRepository,
            IRepository<ProductCategory, Guid> categoryRepository,
            ProductManager productManager)
        {
            _productRepository = productRepository;
            _categoryRepository = categoryRepository;
            _productManager = productManager;
        }

        public async Task<ProductDto> GetAsync(Guid id)
        {
            var product = await _productRepository.GetAsync(id);
            return await MapToProductDtoAsync(product);
        }

        public async Task<PagedResultDto<ProductDto>> GetListAsync(GetProductListDto input)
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
            return ObjectMapper.Map<List<Entities.Product>, List<ProductLookupDto>>(products);
        }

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

            return await MapToProductDtoAsync(product);
        }

        public async Task<ProductDto> UpdateAsync(Guid id, UpdateProductDto input)
        {
            var product = await _productRepository.GetAsync(id);

            // Kategori kontrolü
            if (product.CategoryId != input.CategoryId)
            {
                var categoryExists = await _categoryRepository.AnyAsync(c => c.Id == input.CategoryId && c.IsActive);
                if (!categoryExists)
                {
                    throw new Volo.Abp.BusinessException(
                        code: "Product:CategoryNotFound",
                        message: "Active category not found"
                    );
                }
                product.SetCategory(input.CategoryId);
            }

            // Temel bilgileri güncelle
            product.SetName(input.Name);
            product.SetDescription(input.Description);
            product.SetPrice(input.Price);
            product.SetUnit(input.Unit);
            product.SetImageUrl(input.ImageUrl);
            product.SetDisplayOrder(input.DisplayOrder);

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

        public async Task DeleteAsync(Guid id)
        {
            await _productRepository.DeleteAsync(id);
        }

        public async Task<ProductDto> ActivateAsync(Guid id)
        {
            var product = await _productRepository.GetAsync(id);
            product.Activate();
            await _productRepository.UpdateAsync(product);

            return await MapToProductDtoAsync(product);
        }

        public async Task<ProductDto> DeactivateAsync(Guid id)
        {
            var product = await _productRepository.GetAsync(id);
            product.Deactivate();
            await _productRepository.UpdateAsync(product);

            return await MapToProductDtoAsync(product);
        }

        private async Task<ProductDto> MapToProductDtoAsync(Entities.Product product)
        {
            var dto = ObjectMapper.Map<Entities.Product, ProductDto>(product);

            // Category name (cross-module data)
            var category = await _categoryRepository.GetAsync(product.CategoryId);
            dto.CategoryName = category.Name;

            return dto;
        }
    }
}
