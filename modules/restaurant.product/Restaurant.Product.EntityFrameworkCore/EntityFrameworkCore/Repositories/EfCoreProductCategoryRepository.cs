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
    public class EfCoreProductCategoryRepository : EfCoreRepository<ProductDbContext, ProductCategory, Guid>, IProductCategoryRepository
    {
        public EfCoreProductCategoryRepository(IDbContextProvider<ProductDbContext> dbContextProvider)
            : base(dbContextProvider)
        {
        }

        public async Task<List<ProductCategory>> GetListAsync(
            Guid? parentCategoryId = null,
            bool? isActive = null,
            string? filter = null,
            int skipCount = 0,
            int maxResultCount = int.MaxValue,
            CancellationToken cancellationToken = default)
        {
            var query = await ApplyFilterAsync(parentCategoryId, isActive, filter);

            return await query
                .OrderBy(c => c.DisplayOrder).ThenBy(c => c.Name)
                .Skip(skipCount)
                .Take(maxResultCount)
                .ToListAsync(GetCancellationToken(cancellationToken));
        }

        public async Task<long> GetCountAsync(
            Guid? parentCategoryId = null,
            bool? isActive = null,
            string? filter = null,
            CancellationToken cancellationToken = default)
        {
            var query = await ApplyFilterAsync(parentCategoryId, isActive, filter);

            return await query.LongCountAsync(GetCancellationToken(cancellationToken));
        }

        public async Task<List<ProductCategory>> GetActiveListAsync(CancellationToken cancellationToken = default)
        {
            var query = await GetQueryableAsync();

            return await query
                .Where(c => c.IsActive)
                .OrderBy(c => c.Name)
                .ToListAsync(GetCancellationToken(cancellationToken));
        }

        private async Task<IQueryable<ProductCategory>> ApplyFilterAsync(
            Guid? parentCategoryId,
            bool? isActive,
            string? filter)
        {
            var query = await GetQueryableAsync();

            if (parentCategoryId.HasValue)
            {
                query = query.Where(c => c.ParentCategoryId == parentCategoryId.Value);
            }

            if (isActive.HasValue)
            {
                query = query.Where(c => c.IsActive == isActive.Value);
            }

            if (!string.IsNullOrWhiteSpace(filter))
            {
                query = query.Where(c => c.Name.Contains(filter) || c.Code.Contains(filter));
            }

            return query;
        }
    }
}
