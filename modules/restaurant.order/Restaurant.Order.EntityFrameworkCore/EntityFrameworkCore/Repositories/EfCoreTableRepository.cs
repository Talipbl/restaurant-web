using System;
using System.Collections.Generic;
using System.Linq;
using System.Linq.Dynamic.Core;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Restaurant.Order.Entities;
using Restaurant.Order.Repositories;
using Volo.Abp.Domain.Repositories.EntityFrameworkCore;
using Volo.Abp.EntityFrameworkCore;

namespace Restaurant.Order.EntityFrameworkCore.Repositories
{
    public class EfCoreTableRepository : EfCoreRepository<OrderDbContext, Table, Guid>, ITableRepository
    {
        public EfCoreTableRepository(IDbContextProvider<OrderDbContext> dbContextProvider)
            : base(dbContextProvider)
        {
        }

        public async Task<List<Table>> GetListAsync(
            bool? isOccupied = null,
            string? filter = null,
            string? sorting = null,
            int skipCount = 0,
            int maxResultCount = int.MaxValue,
            CancellationToken cancellationToken = default)
        {
            var query = await ApplyFilterAsync(isOccupied, filter);

            var sort = string.IsNullOrWhiteSpace(sorting) ? nameof(Table.Number) : sorting;

            return await query
                .OrderBy(sort)
                .Skip(skipCount)
                .Take(maxResultCount)
                .ToListAsync(GetCancellationToken(cancellationToken));
        }

        public async Task<long> GetCountAsync(
            bool? isOccupied = null,
            string? filter = null,
            CancellationToken cancellationToken = default)
        {
            var query = await ApplyFilterAsync(isOccupied, filter);

            return await query.LongCountAsync(GetCancellationToken(cancellationToken));
        }

        private async Task<IQueryable<Table>> ApplyFilterAsync(bool? isOccupied, string? filter)
        {
            var query = await GetQueryableAsync();

            if (isOccupied.HasValue)
            {
                query = query.Where(x => x.IsOccupied == isOccupied.Value);
            }

            if (!string.IsNullOrWhiteSpace(filter))
            {
                query = query.Where(x => x.Number.Contains(filter));
            }

            return query;
        }
    }
}
