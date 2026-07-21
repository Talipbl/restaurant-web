using Microsoft.AspNetCore.Authorization;
using Restaurant.Products.Dtos;
using Restaurant.Products.Entities;
using Restaurant.Products.Permissions;
using Restaurant.Shared.Organizations;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Volo.Abp;
using Volo.Abp.Application.Dtos;
using Volo.Abp.Domain.Repositories;

namespace Restaurant.Products.Services
{
    /// <summary>
    /// Bu servisin tüm metotları şube (OrganizationUnit) ID'sini AÇIKÇA parametre olarak alır.
    /// Ambient/current-OU'ya göre çalışan global IMultiOrganizationUnit query filter'ı bu açık
    /// parametreyle çakışır (ör. current OU = A iken organizationUnitId = B için sorgu yapılırsa,
    /// filtre sonucu sessizce A'ya kilitler) - bu yüzden her metotta bilinçli olarak devre dışı
    /// bırakılıyor. Yetkilendirme zaten [Authorize] ile sağlanıyor.
    /// </summary>
    [Authorize(Policy = ProductPermissions.Products.Update)]
    public class ProductAvailabilityAppService : AppService, IProductAvailabilityAppService
    {
        private readonly IRepository<Product, Guid> _productRepository;
        private readonly IRepository<ProductCategory, Guid> _categoryRepository;
        private readonly IRepository<ProductOrganizationUnit, Guid> _productOrganizationUnitRepository;
        private readonly ProductManager _productManager;

        public ProductAvailabilityAppService(
            IRepository<Product, Guid> productRepository,
            IRepository<ProductCategory, Guid> categoryRepository,
            IRepository<ProductOrganizationUnit, Guid> productOrganizationUnitRepository,
            ProductManager productManager)
        {
            _productRepository = productRepository;
            _categoryRepository = categoryRepository;
            _productOrganizationUnitRepository = productOrganizationUnitRepository;
            _productManager = productManager;
        }

        public async Task EnableAsync(Guid productId, Guid organizationUnitId)
        {
            using (DataFilter.Disable<IMultiOrganizationUnit>())
            {
                await _productRepository.GetAsync(productId);
                await _productManager.EnableForOrganizationUnitAsync(productId, organizationUnitId);
            }
        }

        public async Task DisableAsync(Guid productId, Guid organizationUnitId)
        {
            using (DataFilter.Disable<IMultiOrganizationUnit>())
            {
                await _productRepository.GetAsync(productId);
                await _productManager.DisableForOrganizationUnitAsync(productId, organizationUnitId);
            }
        }

        public async Task<List<Guid>> GetOrganizationUnitIdsAsync(Guid productId)
        {
            using (DataFilter.Disable<IMultiOrganizationUnit>())
            {
                await _productRepository.GetAsync(productId);

                var links = await _productOrganizationUnitRepository.GetListAsync(x => x.ProductId == productId);
                return links.Select(x => x.OrganizationUnitId).ToList();
            }
        }

        public async Task<Dictionary<Guid, List<Guid>>> GetOrganizationUnitIdsByProductIdsAsync(List<Guid> productIds)
        {
            using (DataFilter.Disable<IMultiOrganizationUnit>())
            {
                productIds ??= new List<Guid>();

                var links = await _productOrganizationUnitRepository.GetListAsync(x => productIds.Contains(x.ProductId));

                return links
                    .GroupBy(x => x.ProductId)
                    .ToDictionary(g => g.Key, g => g.Select(x => x.OrganizationUnitId).ToList());
            }
        }

        public async Task SetOrganizationUnitsAsync(Guid productId, List<Guid> organizationUnitIds)
        {
            using (DataFilter.Disable<IMultiOrganizationUnit>())
            {
                await _productRepository.GetAsync(productId);

                organizationUnitIds ??= new List<Guid>();

                var existingLinks = await _productOrganizationUnitRepository.GetListAsync(x => x.ProductId == productId);
                var existingIds = existingLinks.Select(x => x.OrganizationUnitId).ToList();

                var toAdd = organizationUnitIds.Except(existingIds);
                var toRemove = existingIds.Except(organizationUnitIds);

                foreach (var organizationUnitId in toAdd)
                {
                    await _productManager.EnableForOrganizationUnitAsync(productId, organizationUnitId);
                }

                foreach (var organizationUnitId in toRemove)
                {
                    await _productManager.DisableForOrganizationUnitAsync(productId, organizationUnitId);
                }
            }
        }

        public async Task<PagedResultDto<ProductDto>> GetAvailableProductsAsync(Guid organizationUnitId, GetProductListInput input)
        {
            using var _ = DataFilter.Disable<IMultiOrganizationUnit>();

            var linkQuery = await _productOrganizationUnitRepository.GetQueryableAsync();
            var productQuery = await _productRepository.GetQueryableAsync();

            var query =
                from link in linkQuery
                where link.OrganizationUnitId == organizationUnitId
                join product in productQuery on link.ProductId equals product.Id
                select product;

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

            var totalCount = query.Count();

            query = query.OrderBy(p => p.DisplayOrder).ThenBy(p => p.Name)
                .Skip(input.SkipCount)
                .Take(input.MaxResultCount);

            var products = query.ToList();

            var dtos = new List<ProductDto>();
            foreach (var product in products)
            {
                var dto = ObjectMapper.Map<Product, ProductDto>(product);
                var category = await _categoryRepository.GetAsync(product.CategoryId);
                dto.CategoryName = category.Name;
                dtos.Add(dto);
            }

            return new PagedResultDto<ProductDto>(totalCount, dtos);
        }
    }
}
