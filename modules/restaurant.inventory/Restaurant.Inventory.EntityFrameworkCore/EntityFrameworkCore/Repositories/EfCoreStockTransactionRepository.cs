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

        public async Task<Dictionary<Guid, decimal>> GetSignedQuantitySumByIngredientAsync(
            IEnumerable<Guid> ingredientIds,
            IEnumerable<StockTransactionType> types,
            DateTime startDate,
            DateTime endDateExclusive,
            CancellationToken cancellationToken = default)
        {
            var idList = ingredientIds.ToList();
            var typeList = types.ToList();

            if (idList.Count == 0)
            {
                return new Dictionary<Guid, decimal>();
            }

            var query = await GetQueryableAsync();

            var grouped = await query
                .Where(t => idList.Contains(t.IngredientId)
                    && typeList.Contains(t.Type)
                    && t.CreationTime >= startDate
                    && t.CreationTime < endDateExclusive)
                .GroupBy(t => t.IngredientId)
                .Select(g => new { IngredientId = g.Key, Sum = g.Sum(x => x.Quantity) })
                .ToListAsync(GetCancellationToken(cancellationToken));

            return grouped.ToDictionary(x => x.IngredientId, x => x.Sum);
        }

        public async Task<Dictionary<Guid, DateTime>> GetLatestActivityTimeByIngredientAsync(
            IEnumerable<Guid> ingredientIds,
            DateTime since,
            CancellationToken cancellationToken = default)
        {
            var idList = ingredientIds.ToList();

            if (idList.Count == 0)
            {
                return new Dictionary<Guid, DateTime>();
            }

            var query = await GetQueryableAsync();

            var grouped = await query
                .Where(t => idList.Contains(t.IngredientId) && t.CreationTime >= since)
                .GroupBy(t => t.IngredientId)
                .Select(g => new { IngredientId = g.Key, LatestActivity = g.Max(t => t.CreationTime) })
                .ToListAsync(GetCancellationToken(cancellationToken));

            return grouped.ToDictionary(x => x.IngredientId, x => x.LatestActivity);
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
