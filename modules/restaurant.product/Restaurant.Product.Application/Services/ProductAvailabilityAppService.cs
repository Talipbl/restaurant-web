using Microsoft.AspNetCore.Authorization;
using Restaurant.Products.Dtos;
using Restaurant.Products.Entities;
using Restaurant.Products.Permissions;
using Restaurant.Products.Repositories;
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
        private readonly IProductOrganizationUnitRepository _productOrganizationUnitRepository;
        private readonly ProductManager _productManager;

        public ProductAvailabilityAppService(
            IRepository<Product, Guid> productRepository,
            IRepository<ProductCategory, Guid> categoryRepository,
            IProductOrganizationUnitRepository productOrganizationUnitRepository,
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

                // Satır varlığı artık "satışa açık" anlamına gelmiyor (bkz. IsAvailableForSale) -
                // maliyet-yalnızca kayıtlar burada listelenmemeli.
                var links = await _productOrganizationUnitRepository.GetListAsync(
                    x => x.ProductId == productId && x.IsAvailableForSale);
                return links.Select(x => x.OrganizationUnitId).ToList();
            }
        }

        public async Task<Dictionary<Guid, List<Guid>>> GetOrganizationUnitIdsByProductIdsAsync(List<Guid> productIds)
        {
            using (DataFilter.Disable<IMultiOrganizationUnit>())
            {
                productIds ??= new List<Guid>();

                var links = await _productOrganizationUnitRepository.GetListAsync(
                    x => productIds.Contains(x.ProductId) && x.IsAvailableForSale);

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

                // Yalnızca hâlihazırda satışa açık olanlar "existing" sayılmalı - maliyet-yalnızca
                // (henüz satışa açılmamış) kayıtlar bu diff'e dahil edilmemeli.
                var existingLinks = await _productOrganizationUnitRepository.GetListAsync(
                    x => x.ProductId == productId && x.IsAvailableForSale);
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
            var totalCount = await _productOrganizationUnitRepository.GetAvailableProductsCountAsync(
                organizationUnitId: organizationUnitId,
                categoryIds: input.CategoryIds,
                isActive: input.IsActive,
                isAvailableInMenu: input.IsAvailableInMenu,
                filter: input.Filter);

            var products = await _productOrganizationUnitRepository.GetAvailableProductsAsync(
                organizationUnitId: organizationUnitId,
                categoryIds: input.CategoryIds,
                isActive: input.IsActive,
                isAvailableInMenu: input.IsAvailableInMenu,
                filter: input.Filter,
                skipCount: input.SkipCount,
                maxResultCount: input.MaxResultCount);

            if (products.Count == 0)
            {
                return new PagedResultDto<ProductDto>(totalCount, new List<ProductDto>());
            }

            // Sayfa başına sabit sayıda toplu sorgu (bkz. REST-75) - ürün başına ayrı kategori ve
            // ProductOrganizationUnit sorgusu yerine, sayfadaki tüm ürünler için tek seferde çekilir.
            var categoryIds = products.Select(p => p.CategoryId).Distinct().ToList();
            var categoryNameById = (await _categoryRepository.GetListAsync(c => categoryIds.Contains(c.Id)))
                .ToDictionary(c => c.Id, c => c.Name);

            var productIds = products.Select(p => p.Id).ToList();
            Dictionary<Guid, ProductOrganizationUnit> costLinkByProductId;
            using (DataFilter.Disable<IMultiOrganizationUnit>())
            {
                var links = await _productOrganizationUnitRepository.GetListAsync(
                    x => productIds.Contains(x.ProductId) && x.OrganizationUnitId == organizationUnitId);

                costLinkByProductId = links.ToDictionary(x => x.ProductId);
            }

            var dtos = new List<ProductDto>();
            foreach (var product in products)
            {
                var dto = ObjectMapper.Map<Product, ProductDto>(product);
                dto.CategoryName = categoryNameById.TryGetValue(product.CategoryId, out var categoryName) ? categoryName : null;

                if (costLinkByProductId.TryGetValue(product.Id, out var link))
                {
                    dto.Cost = link.Cost;
                    if (link.Cost is > 0)
                    {
                        dto.ProfitMargin = ((product.Price - link.Cost.Value) / link.Cost.Value) * 100;
                        dto.ProfitAmount = product.Price - link.Cost.Value;
                    }
                }

                dtos.Add(dto);
            }

            return new PagedResultDto<ProductDto>(totalCount, dtos);
        }
    }
}
