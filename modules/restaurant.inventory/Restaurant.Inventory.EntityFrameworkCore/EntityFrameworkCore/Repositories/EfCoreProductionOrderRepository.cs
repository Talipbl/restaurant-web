using System;
using System.Collections.Generic;
using System.Linq;
using System.Linq.Dynamic.Core;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Restaurant.Inventory.Entities;
using Restaurant.Inventory.Repositories;
using Volo.Abp.Domain.Repositories.EntityFrameworkCore;
using Volo.Abp.EntityFrameworkCore;

namespace Restaurant.Inventory.EntityFrameworkCore.Repositories
{
    public class EfCoreProductionOrderRepository : EfCoreRepository<InventoryDbContext, ProductionOrder, Guid>, IProductionOrderRepository
    {
        public EfCoreProductionOrderRepository(IDbContextProvider<InventoryDbContext> dbContextProvider)
            : base(dbContextProvider)
        {
        }

        public async Task<List<ProductionOrder>> GetListAsync(
            Guid? recipeId = null,
            DateTime? fromDate = null,
            DateTime? toDate = null,
            string? sorting = null,
            int skipCount = 0,
            int maxResultCount = int.MaxValue,
            CancellationToken cancellationToken = default)
        {
            var query = await ApplyFilterAsync(recipeId, fromDate, toDate);

            var sort = string.IsNullOrWhiteSpace(sorting) ? $"{nameof(ProductionOrder.CreationTime)} DESC" : sorting;

            return await query
                .Include(x => x.Lines)
                .OrderBy(sort)
                .Skip(skipCount)
                .Take(maxResultCount)
                .ToListAsync(GetCancellationToken(cancellationToken));
        }

        public async Task<long> GetCountAsync(
            Guid? recipeId = null,
            DateTime? fromDate = null,
            DateTime? toDate = null,
            CancellationToken cancellationToken = default)
        {
            var query = await ApplyFilterAsync(recipeId, fromDate, toDate);

            return await query.LongCountAsync(GetCancellationToken(cancellationToken));
        }

        private async Task<IQueryable<ProductionOrder>> ApplyFilterAsync(
            Guid? recipeId,
            DateTime? fromDate,
            DateTime? toDate)
        {
            var query = await GetQueryableAsync();

            if (recipeId.HasValue)
            {
                query = query.Where(x => x.RecipeId == recipeId.Value);
            }

            if (fromDate.HasValue)
            {
                query = query.Where(x => x.ProducedAt >= fromDate.Value.Date);
            }

            if (toDate.HasValue)
            {
                query = query.Where(x => x.ProducedAt < toDate.Value.Date.AddDays(1));
            }

            return query;
        }
    }
}
