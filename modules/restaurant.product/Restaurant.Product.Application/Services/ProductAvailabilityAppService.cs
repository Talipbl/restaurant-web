using Microsoft.AspNetCore.Authorization;
using Restaurant.Products.Dtos;
using Restaurant.Products.Entities;
using Restaurant.Products.Permissions;
using Restaurant.Products.Repositories;
using Restaurant.Shared.Enums;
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
    ///
    /// bkz. REST-203: "satışa açık" artık ProductVariant bazlı bir kavram (ProductOrganizationUnit.
    /// ProductVariantId). Bu servisin dış sözleşmesi (productId parametreleri) KORUNUYOR - Products
    /// sayfası hâlâ Product.Id ile çalışıyor; içeride varsayılan varyanta çözülüyor (tek-varyantlı
    /// ürünlerde "varyant" kullanıcı için görünmez bir kavram kalmalı, bkz. ProductManager.GetDefaultVariantAsync).
    /// </summary>
    [Authorize(Policy = ProductPermissions.Products.Update)]
    public class ProductAvailabilityAppService : AppService, IProductAvailabilityAppService
    {
        private readonly IRepository<Product, Guid> _productRepository;
        private readonly IProductVariantRepository _productVariantRepository;
        private readonly IProductVariantPriceRepository _productVariantPriceRepository;
        private readonly IProductOrganizationUnitRepository _productOrganizationUnitRepository;
        private readonly ProductManager _productManager;

        public ProductAvailabilityAppService(
            IRepository<Product, Guid> productRepository,
            IProductVariantRepository productVariantRepository,
            IProductVariantPriceRepository productVariantPriceRepository,
            IProductOrganizationUnitRepository productOrganizationUnitRepository,
            ProductManager productManager)
        {
            _productRepository = productRepository;
            _productVariantRepository = productVariantRepository;
            _productVariantPriceRepository = productVariantPriceRepository;
            _productOrganizationUnitRepository = productOrganizationUnitRepository;
            _productManager = productManager;
        }

        public async Task EnableAsync(Guid productId, Guid organizationUnitId)
        {
            using (DataFilter.Disable<IMultiOrganizationUnit>())
            {
                var defaultVariant = await _productManager.GetDefaultVariantAsync(productId);
                await _productManager.EnableForOrganizationUnitAsync(defaultVariant.Id, organizationUnitId);
            }
        }

        public async Task DisableAsync(Guid productId, Guid organizationUnitId)
        {
            using (DataFilter.Disable<IMultiOrganizationUnit>())
            {
                var defaultVariant = await _productManager.GetDefaultVariantAsync(productId);
                await _productManager.DisableForOrganizationUnitAsync(defaultVariant.Id, organizationUnitId);
            }
        }

        public async Task<List<Guid>> GetOrganizationUnitIdsAsync(Guid productId)
        {
            using (DataFilter.Disable<IMultiOrganizationUnit>())
            {
                var defaultVariant = await _productManager.GetDefaultVariantAsync(productId);

                // Satır varlığı artık "satışa açık" anlamına gelmiyor (bkz. IsAvailableForSale) -
                // maliyet-yalnızca kayıtlar burada listelenmemeli.
                var links = await _productOrganizationUnitRepository.GetListAsync(
                    x => x.ProductVariantId == defaultVariant.Id && x.IsAvailableForSale);
                return links.Select(x => x.OrganizationUnitId).ToList();
            }
        }

        public async Task<Dictionary<Guid, List<Guid>>> GetOrganizationUnitIdsByProductIdsAsync(List<Guid> productIds)
        {
            using (DataFilter.Disable<IMultiOrganizationUnit>())
            {
                productIds ??= new List<Guid>();

                var defaultVariants = await _productVariantRepository.GetListAsync(
                    v => productIds.Contains(v.ProductId) && v.IsDefault);
                var productIdByVariantId = defaultVariants.ToDictionary(v => v.Id, v => v.ProductId);
                var variantIds = defaultVariants.Select(v => v.Id).ToList();

                var links = await _productOrganizationUnitRepository.GetListAsync(
                    x => variantIds.Contains(x.ProductVariantId) && x.IsAvailableForSale);

                return links
                    .GroupBy(x => productIdByVariantId[x.ProductVariantId])
                    .ToDictionary(g => g.Key, g => g.Select(x => x.OrganizationUnitId).ToList());
            }
        }

        public async Task SetOrganizationUnitsAsync(Guid productId, List<Guid> organizationUnitIds)
        {
            using (DataFilter.Disable<IMultiOrganizationUnit>())
            {
                var defaultVariant = await _productManager.GetDefaultVariantAsync(productId);

                organizationUnitIds ??= new List<Guid>();

                // Yalnızca hâlihazırda satışa açık olanlar "existing" sayılmalı - maliyet-yalnızca
                // (henüz satışa açılmamış) kayıtlar bu diff'e dahil edilmemeli.
                var existingLinks = await _productOrganizationUnitRepository.GetListAsync(
                    x => x.ProductVariantId == defaultVariant.Id && x.IsAvailableForSale);
                var existingIds = existingLinks.Select(x => x.OrganizationUnitId).ToList();

                var toAdd = organizationUnitIds.Except(existingIds);
                var toRemove = existingIds.Except(organizationUnitIds);

                foreach (var organizationUnitId in toAdd)
                {
                    await _productManager.EnableForOrganizationUnitAsync(defaultVariant.Id, organizationUnitId);
                }

                foreach (var organizationUnitId in toRemove)
                {
                    await _productManager.DisableForOrganizationUnitAsync(defaultVariant.Id, organizationUnitId);
                }
            }
        }

        public async Task<PagedResultDto<ProductLookupDto>> GetAvailableProductsAsync(Guid organizationUnitId, GetProductListInput input)
        {
            var totalCount = await _productOrganizationUnitRepository.GetAvailableProductsCountAsync(
                organizationUnitId: organizationUnitId,
                categoryIds: input.CategoryIds,
                isActive: input.IsActive,
                isAvailableInMenu: input.IsAvailableInMenu,
                filter: input.Filter);

            var variants = await _productOrganizationUnitRepository.GetAvailableProductsAsync(
                organizationUnitId: organizationUnitId,
                categoryIds: input.CategoryIds,
                isActive: input.IsActive,
                isAvailableInMenu: input.IsAvailableInMenu,
                filter: input.Filter,
                skipCount: input.SkipCount,
                maxResultCount: input.MaxResultCount);

            if (variants.Count == 0)
            {
                return new PagedResultDto<ProductLookupDto>(totalCount, new List<ProductLookupDto>());
            }

            // Sayfa başına sabit sayıda toplu sorgu (bkz. REST-75) - varyant başına ayrı Product
            // sorgusu yerine, sayfadaki tüm varyantların sahibi Product'ları tek seferde çekilir.
            var productIds = variants.Select(v => v.ProductId).Distinct().ToList();
            var productDict = (await _productRepository.GetListAsync(p => productIds.Contains(p.Id)))
                .ToDictionary(p => p.Id);

            var effectivePriceByVariantId = new Dictionary<Guid, decimal>();
            if (input.SalesChannel.HasValue)
            {
                var salesChannel = (SalesChannel)input.SalesChannel.Value;
                var variantIds = variants.Select(v => v.Id).ToList();
                List<ProductVariantPrice> priceOverrides;

                using (DataFilter.Disable<IMultiOrganizationUnit>())
                {
                    priceOverrides = await _productVariantPriceRepository.GetListAsync(p =>
                        variantIds.Contains(p.ProductVariantId)
                        && p.OrganizationUnitId == organizationUnitId
                        && (p.SalesChannel == salesChannel || p.SalesChannel == null));
                }

                var overridesByVariantId = priceOverrides.ToLookup(p => p.ProductVariantId);
                foreach (var variant in variants)
                {
                    var candidates = overridesByVariantId[variant.Id];
                    var effectiveOverride = candidates.FirstOrDefault(p => p.SalesChannel == salesChannel)
                        ?? candidates.FirstOrDefault(p => p.SalesChannel == null);
                    if (effectiveOverride != null)
                    {
                        effectivePriceByVariantId[variant.Id] = effectiveOverride.Price;
                    }
                }
            }

            var dtos = variants.Select(v =>
            {
                productDict.TryGetValue(v.ProductId, out var product);
                var price = effectivePriceByVariantId.TryGetValue(v.Id, out var effectivePrice)
                    ? effectivePrice
                    : v.Price;

                return new ProductLookupDto
                {
                    Id = v.Id,
                    ProductId = v.ProductId,
                    Name = v.Name != null ? $"{product?.Name} - {v.Name}" : product?.Name ?? string.Empty,
                    Code = v.Code,
                    Price = price,
                    StockMode = v.StockMode
                };
            }).ToList();

            return new PagedResultDto<ProductLookupDto>(totalCount, dtos);
        }
    }
}
