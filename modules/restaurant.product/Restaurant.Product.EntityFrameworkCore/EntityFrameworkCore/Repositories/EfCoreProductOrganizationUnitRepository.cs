using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Restaurant.Products.Entities;
using Restaurant.Products.Repositories;
using Restaurant.Shared.Organizations;
using Volo.Abp.Domain.Repositories.EntityFrameworkCore;
using Volo.Abp.EntityFrameworkCore;

namespace Restaurant.Products.EntityFrameworkCore.Repositories
{
    public class EfCoreProductOrganizationUnitRepository : EfCoreRepository<ProductDbContext, ProductOrganizationUnit, Guid>, IProductOrganizationUnitRepository
    {
        public EfCoreProductOrganizationUnitRepository(IDbContextProvider<ProductDbContext> dbContextProvider)
            : base(dbContextProvider)
        {
        }

        public async Task<List<ProductVariant>> GetAvailableProductsAsync(
            Guid organizationUnitId,
            List<Guid>? categoryIds = null,
            bool? isActive = null,
            bool? isAvailableInMenu = null,
            string? filter = null,
            int skipCount = 0,
            int maxResultCount = int.MaxValue,
            CancellationToken cancellationToken = default)
        {
            // OU ID açıkça verildi; ambient/current-OU global filtresi bu sorguyla çakışır.
            // Sorgu deferred execution olduğundan, filtre disable/enable kapsamı ToListAsync'i de kapsamalı.
            using (DataFilter.Disable<IMultiOrganizationUnit>())
            {
                var query = await BuildQueryAsync(organizationUnitId, categoryIds, isActive, isAvailableInMenu, filter);

                return await query
                    .OrderBy(v => v.DisplayOrder).ThenBy(v => v.Name)
                    .Skip(skipCount)
                    .Take(maxResultCount)
                    .ToListAsync(GetCancellationToken(cancellationToken));
            }
        }

        public async Task<long> GetAvailableProductsCountAsync(
            Guid organizationUnitId,
            List<Guid>? categoryIds = null,
            bool? isActive = null,
            bool? isAvailableInMenu = null,
            string? filter = null,
            CancellationToken cancellationToken = default)
        {
            using (DataFilter.Disable<IMultiOrganizationUnit>())
            {
                var query = await BuildQueryAsync(organizationUnitId, categoryIds, isActive, isAvailableInMenu, filter);

                return await query.LongCountAsync(GetCancellationToken(cancellationToken));
            }
        }

        /// <summary>bkz. REST-203 - satışa açık kaydı artık ProductVariant'a bağlı; sahibi Product'ın filtre alanlarına göre süzülür.</summary>
        private async Task<IQueryable<ProductVariant>> BuildQueryAsync(
            Guid organizationUnitId,
            List<Guid>? categoryIds,
            bool? isActive,
            bool? isAvailableInMenu,
            string? filter)
        {
            var dbContext = await GetDbContextAsync();

            var query =
                from link in dbContext.ProductOrganizationUnits
                where link.OrganizationUnitId == organizationUnitId && link.IsAvailableForSale
                join variant in dbContext.ProductVariants on link.ProductVariantId equals variant.Id
                join product in dbContext.Products on variant.ProductId equals product.Id
                select new { variant, product };

            if (categoryIds != null && categoryIds.Count > 0)
            {
                query = query.Where(x => categoryIds.Contains(x.product.CategoryId));
            }

            if (isActive.HasValue)
            {
                query = query.Where(x => x.product.IsActive == isActive.Value);
            }

            if (isAvailableInMenu.HasValue)
            {
                query = query.Where(x => x.product.IsAvailableInMenu == isAvailableInMenu.Value);
            }

            if (!string.IsNullOrWhiteSpace(filter))
            {
                query = query.Where(x =>
                    x.product.Name.Contains(filter) ||
                    x.product.Code.Contains(filter) ||
                    x.variant.Code.Contains(filter));
            }

            return query.Select(x => x.variant);
        }
    }
}
