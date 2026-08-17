using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Restaurant.Products.Entities;
using Restaurant.Products.Repositories;
using Volo.Abp.Domain.Repositories.EntityFrameworkCore;
using Volo.Abp.EntityFrameworkCore;

namespace Restaurant.Products.EntityFrameworkCore.Repositories
{
    public class EfCoreProductRepository : EfCoreRepository<ProductDbContext, Product, Guid>, IProductRepository
    {
        public EfCoreProductRepository(IDbContextProvider<ProductDbContext> dbContextProvider)
            : base(dbContextProvider)
        {
        }

        public async Task<List<Product>> GetListAsync(
            List<Guid>? categoryIds = null,
            bool? isActive = null,
            bool? isAvailableInMenu = null,
            string? filter = null,
            Guid? organizationUnitId = null,
            string? sorting = null,
            int skipCount = 0,
            int maxResultCount = int.MaxValue,
            CancellationToken cancellationToken = default)
        {
            var query = await ApplyFilterAsync(categoryIds, isActive, isAvailableInMenu, filter, organizationUnitId);

            // bkz. REST-203: Price artık Product'ta değil, varsayılan ProductVariant'ta - sıralama
            // varsayılan varyantın fiyatına göre yapılır (korelasyonlu alt sorgu).
            query = !string.IsNullOrWhiteSpace(sorting)
                ? sorting switch
                {
                    "Name" => query.OrderBy(p => p.Name),
                    "Name DESC" => query.OrderByDescending(p => p.Name),
                    "Price" => query.OrderBy(p => p.Variants.Where(v => v.IsDefault).Select(v => v.Price).FirstOrDefault()),
                    "Price DESC" => query.OrderByDescending(p => p.Variants.Where(v => v.IsDefault).Select(v => v.Price).FirstOrDefault()),
                    _ => query.OrderBy(p => p.DisplayOrder).ThenBy(p => p.Name)
                }
                : query.OrderBy(p => p.DisplayOrder).ThenBy(p => p.Name);

            return await query
                .Skip(skipCount)
                .Take(maxResultCount)
                .ToListAsync(GetCancellationToken(cancellationToken));
        }

        public async Task<long> GetCountAsync(
            List<Guid>? categoryIds = null,
            bool? isActive = null,
            bool? isAvailableInMenu = null,
            string? filter = null,
            Guid? organizationUnitId = null,
            CancellationToken cancellationToken = default)
        {
            var query = await ApplyFilterAsync(categoryIds, isActive, isAvailableInMenu, filter, organizationUnitId);

            return await query.LongCountAsync(GetCancellationToken(cancellationToken));
        }

        public async Task<List<Product>> GetActiveListAsync(CancellationToken cancellationToken = default)
        {
            var query = await GetQueryableAsync();

            return await query
                .Where(p => p.IsActive)
                .OrderBy(p => p.Name)
                .ToListAsync(GetCancellationToken(cancellationToken));
        }

        private async Task<IQueryable<Product>> ApplyFilterAsync(
            List<Guid>? categoryIds,
            bool? isActive,
            bool? isAvailableInMenu,
            string? filter,
            Guid? organizationUnitId)
        {
            var query = await GetQueryableAsync();

            if (categoryIds != null && categoryIds.Count > 0)
            {
                query = query.Where(p => categoryIds.Contains(p.CategoryId));
            }

            if (isActive.HasValue)
            {
                query = query.Where(p => p.IsActive == isActive.Value);
            }

            if (isAvailableInMenu.HasValue)
            {
                query = query.Where(p => p.IsAvailableInMenu == isAvailableInMenu.Value);
            }

            if (!string.IsNullOrWhiteSpace(filter))
            {
                query = query.Where(p =>
                    p.Name.Contains(filter) ||
                    p.Code.Contains(filter));
            }

            if (organizationUnitId.HasValue)
            {
                // bkz. REST-203: "satışa açık" artık varyant bazlı - Product.Variants ->
                // ProductVariant.ProductOrganizationUnits zincirinden geçilir.
                query = query.Where(p => p.Variants.Any(v => v.ProductOrganizationUnits.Any(
                    po => po.OrganizationUnitId == organizationUnitId.Value && po.IsAvailableForSale)));
            }

            return query;
        }
    }
}
