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
    public class EfCoreProductCostSnapshotRepository : EfCoreRepository<ProductDbContext, ProductCostSnapshot, Guid>, IProductCostSnapshotRepository
    {
        public EfCoreProductCostSnapshotRepository(IDbContextProvider<ProductDbContext> dbContextProvider)
            : base(dbContextProvider)
        {
        }

        public async Task<List<ProductCostSnapshot>> GetListAsync(
            Guid organizationUnitId,
            Guid productVariantId,
            DateTime? fromDate = null,
            DateTime? toDate = null,
            CancellationToken cancellationToken = default)
        {
            var query = await GetQueryableAsync();

            query = query.Where(s =>
                s.OrganizationUnitId == organizationUnitId &&
                s.ProductVariantId == productVariantId);

            if (fromDate.HasValue)
            {
                query = query.Where(s => s.CreationTime >= fromDate.Value);
            }

            if (toDate.HasValue)
            {
                query = query.Where(s => s.CreationTime <= toDate.Value);
            }

            return await query
                .OrderBy(s => s.CreationTime)
                .ToListAsync(GetCancellationToken(cancellationToken));
        }
    }
}
