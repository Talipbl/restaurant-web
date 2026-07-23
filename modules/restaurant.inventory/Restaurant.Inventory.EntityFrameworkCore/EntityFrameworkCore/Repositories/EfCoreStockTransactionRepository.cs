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
    public class EfCoreStockTransactionRepository : EfCoreRepository<InventoryDbContext, StockTransaction, Guid>, IStockTransactionRepository
    {
        public EfCoreStockTransactionRepository(IDbContextProvider<InventoryDbContext> dbContextProvider)
            : base(dbContextProvider)
        {
        }

        public async Task<List<StockTransaction>> GetListAsync(
            Guid? ingredientId = null,
            StockTransactionType? type = null,
            DateTime? startDate = null,
            DateTime? endDate = null,
            int skipCount = 0,
            int maxResultCount = int.MaxValue,
            CancellationToken cancellationToken = default)
        {
            var query = await ApplyFilterAsync(ingredientId, type, startDate, endDate);

            return await query
                .OrderByDescending(t => t.CreationTime)
                .Skip(skipCount)
                .Take(maxResultCount)
                .ToListAsync(GetCancellationToken(cancellationToken));
        }

        public async Task<long> GetCountAsync(
            Guid? ingredientId = null,
            StockTransactionType? type = null,
            DateTime? startDate = null,
            DateTime? endDate = null,
            CancellationToken cancellationToken = default)
        {
            var query = await ApplyFilterAsync(ingredientId, type, startDate, endDate);

            return await query.LongCountAsync(GetCancellationToken(cancellationToken));
        }

        private async Task<IQueryable<StockTransaction>> ApplyFilterAsync(
            Guid? ingredientId,
            StockTransactionType? type,
            DateTime? startDate,
            DateTime? endDate)
        {
            var query = await GetQueryableAsync();

            if (ingredientId.HasValue)
            {
                query = query.Where(t => t.IngredientId == ingredientId.Value);
            }

            if (type.HasValue)
            {
                query = query.Where(t => t.Type == type.Value);
            }

            if (startDate.HasValue)
            {
                query = query.Where(t => t.CreationTime >= startDate.Value);
            }

            if (endDate.HasValue)
            {
                query = query.Where(t => t.CreationTime <= endDate.Value);
            }

            return query;
        }
    }
}
