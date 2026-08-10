using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Restaurant.Inventory.Entities;
using Restaurant.Inventory.Repositories;
using Volo.Abp.Domain.Repositories.EntityFrameworkCore;
using Volo.Abp.EntityFrameworkCore;

namespace Restaurant.Inventory.EntityFrameworkCore.Repositories
{
    public class EfCoreStockBatchRepository : EfCoreRepository<InventoryDbContext, StockBatch, Guid>, IStockBatchRepository
    {
        public EfCoreStockBatchRepository(IDbContextProvider<InventoryDbContext> dbContextProvider)
            : base(dbContextProvider)
        {
        }

        public async Task<StockBatch?> FindAsync(
            Guid ingredientId,
            string? batchNumber,
            DateTime? expirationDate,
            CancellationToken cancellationToken = default)
        {
            var query = await GetQueryableAsync();
            var normalizedExpiration = expirationDate?.Date;

            return await query.FirstOrDefaultAsync(
                b => b.IngredientId == ingredientId
                    && b.BatchNumber == batchNumber
                    && b.ExpirationDate == normalizedExpiration,
                GetCancellationToken(cancellationToken));
        }

        public async Task<List<StockBatch>> GetFefoOrderedWithStockAsync(
            Guid ingredientId,
            CancellationToken cancellationToken = default)
        {
            var query = await GetQueryableAsync();

            return await query
                .Where(b => b.IngredientId == ingredientId && b.Quantity > 0)
                .OrderBy(b => b.ExpirationDate.HasValue ? 0 : 1)
                .ThenBy(b => b.ExpirationDate)
                .ToListAsync(GetCancellationToken(cancellationToken));
        }

        public async Task<List<StockBatch>> GetExpiredWithStockAsync(
            Guid ingredientId,
            DateTime asOf,
            CancellationToken cancellationToken = default)
        {
            var query = await GetQueryableAsync();
            var asOfDate = asOf.Date;

            return await query
                .Where(b => b.IngredientId == ingredientId
                    && b.Quantity > 0
                    && b.ExpirationDate.HasValue
                    && b.ExpirationDate.Value < asOfDate)
                .ToListAsync(GetCancellationToken(cancellationToken));
        }

        public async Task<List<StockBatch>> GetExpiringAsync(
            Guid organizationUnitId,
            DateTime thresholdDateInclusive,
            CancellationToken cancellationToken = default)
        {
            var query = await GetQueryableAsync();
            var threshold = thresholdDateInclusive.Date;

            return await query
                .Where(b => b.OrganizationUnitId == organizationUnitId
                    && b.Quantity > 0
                    && b.ExpirationDate.HasValue
                    && b.ExpirationDate.Value <= threshold)
                .OrderBy(b => b.ExpirationDate)
                .ToListAsync(GetCancellationToken(cancellationToken));
        }
    }
}
