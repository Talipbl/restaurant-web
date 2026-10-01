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
    public class EfCoreStockCountRepository : EfCoreRepository<InventoryDbContext, StockCount, Guid>, IStockCountRepository
    {
        public EfCoreStockCountRepository(IDbContextProvider<InventoryDbContext> dbContextProvider)
            : base(dbContextProvider)
        {
        }

        public async Task<List<StockCount>> GetListAsync(
            int? status = null,
            DateTime? fromDate = null,
            DateTime? toDate = null,
            string? sorting = null,
            int skipCount = 0,
            int maxResultCount = int.MaxValue,
            CancellationToken cancellationToken = default)
        {
            var query = await ApplyFilterAsync(status, fromDate, toDate);

            query = string.IsNullOrWhiteSpace(sorting) || sorting == $"{nameof(StockCount.CreationTime)} DESC"
                ? query.OrderByDescending(x => x.CreationTime)
                : query.OrderBy(x => x.CreationTime);

            return await query
                .Include(x => x.Lines)
                .Skip(skipCount)
                .Take(maxResultCount)
                .ToListAsync(GetCancellationToken(cancellationToken));
        }

        public async Task<long> GetCountAsync(
            int? status = null,
            DateTime? fromDate = null,
            DateTime? toDate = null,
            CancellationToken cancellationToken = default)
        {
            var query = await ApplyFilterAsync(status, fromDate, toDate);

            return await query.LongCountAsync(GetCancellationToken(cancellationToken));
        }

        public async Task<int> GetCountForDateAsync(DateTime date, CancellationToken cancellationToken = default)
        {
            var query = await GetQueryableAsync();

            return await query.CountAsync(x => x.CreationTime.Date == date.Date, GetCancellationToken(cancellationToken));
        }

        public async Task<bool> HasOpenSessionAsync(CancellationToken cancellationToken = default)
        {
            var query = await GetQueryableAsync();

            return await query.AnyAsync(
                x => x.Status == StockCountStatus.Draft || x.Status == StockCountStatus.Counting,
                GetCancellationToken(cancellationToken));
        }

        private async Task<IQueryable<StockCount>> ApplyFilterAsync(
            int? status,
            DateTime? fromDate,
            DateTime? toDate)
        {
            var query = await GetQueryableAsync();

            if (status.HasValue)
            {
                query = query.Where(x => (int)x.Status == status.Value);
            }

            if (fromDate.HasValue)
            {
                query = query.Where(x => x.CreationTime >= fromDate.Value.Date);
            }

            if (toDate.HasValue)
            {
                query = query.Where(x => x.CreationTime < toDate.Value.Date.AddDays(1));
            }

            return query;
        }
    }
}
