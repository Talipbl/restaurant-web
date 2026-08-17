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
    public class EfCoreProductVariantRepository : EfCoreRepository<ProductDbContext, ProductVariant, Guid>, IProductVariantRepository
    {
        public EfCoreProductVariantRepository(IDbContextProvider<ProductDbContext> dbContextProvider)
            : base(dbContextProvider)
        {
        }

        public async Task<List<ProductVariant>> GetListByProductIdAsync(Guid productId, CancellationToken cancellationToken = default)
        {
            var query = await GetQueryableAsync();

            return await query
                .Where(v => v.ProductId == productId)
                .OrderBy(v => v.DisplayOrder).ThenBy(v => v.Name)
                .ToListAsync(GetCancellationToken(cancellationToken));
        }

        public async Task<ProductVariant?> GetDefaultAsync(Guid productId, CancellationToken cancellationToken = default)
        {
            var query = await GetQueryableAsync();

            return await query
                .Where(v => v.ProductId == productId && v.IsDefault)
                .FirstOrDefaultAsync(GetCancellationToken(cancellationToken));
        }

        public async Task<long> CountByProductIdAsync(Guid productId, CancellationToken cancellationToken = default)
        {
            var query = await GetQueryableAsync();

            return await query
                .Where(v => v.ProductId == productId)
                .LongCountAsync(GetCancellationToken(cancellationToken));
        }

        public async Task<List<ProductVariant>> GetActiveListWithProductAsync(CancellationToken cancellationToken = default)
        {
            var query = await GetQueryableAsync();

            return await query
                .Where(v => v.IsActive)
                .OrderBy(v => v.DisplayOrder).ThenBy(v => v.Name)
                .ToListAsync(GetCancellationToken(cancellationToken));
        }
    }
}
