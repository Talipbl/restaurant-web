using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Restaurant.Inventory.Entities;
using Restaurant.Inventory.Repositories;
using Restaurant.Shared.Core.Extensions;
using Volo.Abp.Domain.Repositories.EntityFrameworkCore;
using Volo.Abp.EntityFrameworkCore;

namespace Restaurant.Inventory.EntityFrameworkCore.Repositories
{
    public class EfCoreStockTransferRepository : EfCoreRepository<InventoryDbContext, StockTransfer, Guid>, IStockTransferRepository
    {
        public EfCoreStockTransferRepository(IDbContextProvider<InventoryDbContext> dbContextProvider)
            : base(dbContextProvider)
        {
        }

        public async Task<List<StockTransfer>> GetListAsync(
            Guid organizationUnitId,
            int? status = null,
            DateTime? fromDate = null,
            DateTime? toDate = null,
            string? sorting = null,
            int skipCount = 0,
            int maxResultCount = int.MaxValue,
            CancellationToken cancellationToken = default)
        {
            var query = await ApplyFilterAsync(organizationUnitId, status, fromDate, toDate);

            query = query.OrderByDynamic(sorting.IsNullOrEmpty() ? "creationTime desc" : sorting);

            return await query
                .Include(x => x.Lines)
                .Skip(skipCount)
                .Take(maxResultCount)
                .ToListAsync(GetCancellationToken(cancellationToken));
        }

        public async Task<long> GetCountAsync(
            Guid organizationUnitId,
            int? status = null,
            DateTime? fromDate = null,
            DateTime? toDate = null,
            CancellationToken cancellationToken = default)
        {
            var query = await ApplyFilterAsync(organizationUnitId, status, fromDate, toDate);

            return await query.LongCountAsync(GetCancellationToken(cancellationToken));
        }

        public async Task<int> GetCountForDateAsync(Guid sourceOrganizationUnitId, DateTime date, CancellationToken cancellationToken = default)
        {
            var query = await GetQueryableAsync();

            return await query.CountAsync(
                x => x.SourceOrganizationUnitId == sourceOrganizationUnitId && x.CreationTime.Date == date.Date,
                GetCancellationToken(cancellationToken));
        }

        public async Task<int> GetIncomingInTransitCountAsync(Guid destinationOrganizationUnitId, CancellationToken cancellationToken = default)
        {
            var query = await GetQueryableAsync();

            return await query.CountAsync(
                x => x.DestinationOrganizationUnitId == destinationOrganizationUnitId && x.Status == StockTransferStatus.Sent,
                GetCancellationToken(cancellationToken));
        }

        private async Task<IQueryable<StockTransfer>> ApplyFilterAsync(
            Guid organizationUnitId,
            int? status,
            DateTime? fromDate,
            DateTime? toDate)
        {
            var query = await GetQueryableAsync();

            query = query.Where(x => x.SourceOrganizationUnitId == organizationUnitId || x.DestinationOrganizationUnitId == organizationUnitId);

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
