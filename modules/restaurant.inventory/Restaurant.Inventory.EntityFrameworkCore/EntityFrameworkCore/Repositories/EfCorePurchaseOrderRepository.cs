using System;
using System.Collections.Generic;
using System.Linq;
using System.Linq.Dynamic.Core;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Restaurant.Inventory.Entities;
using Restaurant.Inventory.Repositories;
using Restaurant.Shared.Organizations;
using Volo.Abp.Data;
using Volo.Abp.Domain.Repositories.EntityFrameworkCore;
using Volo.Abp.EntityFrameworkCore;

namespace Restaurant.Inventory.EntityFrameworkCore.Repositories
{
    public class EfCorePurchaseOrderRepository : EfCoreRepository<InventoryDbContext, PurchaseOrder, Guid>, IPurchaseOrderRepository
    {
        private readonly IDataFilter _dataFilter;

        public EfCorePurchaseOrderRepository(IDbContextProvider<InventoryDbContext> dbContextProvider, IDataFilter dataFilter)
            : base(dbContextProvider)
        {
            _dataFilter = dataFilter;
        }

        public async Task<List<PurchaseOrder>> GetListAsync(
            Guid? supplierId = null,
            int? status = null,
            string? filter = null,
            DateTime? fromDate = null,
            DateTime? toDate = null,
            string? sorting = null,
            int skipCount = 0,
            int maxResultCount = int.MaxValue,
            CancellationToken cancellationToken = default)
        {
            var query = await ApplyFilterAsync(supplierId, status, filter, fromDate, toDate);

            var sort = string.IsNullOrWhiteSpace(sorting) ? $"{nameof(PurchaseOrder.CreationTime)} DESC" : sorting;

            return await query
                .Include(x => x.Lines)
                .OrderBy(sort)
                .Skip(skipCount)
                .Take(maxResultCount)
                .ToListAsync(GetCancellationToken(cancellationToken));
        }

        public async Task<long> GetCountAsync(
            Guid? supplierId = null,
            int? status = null,
            string? filter = null,
            DateTime? fromDate = null,
            DateTime? toDate = null,
            CancellationToken cancellationToken = default)
        {
            var query = await ApplyFilterAsync(supplierId, status, filter, fromDate, toDate);

            return await query.LongCountAsync(GetCancellationToken(cancellationToken));
        }

        public async Task<int> GetCountForDateAsync(DateTime date, CancellationToken cancellationToken = default)
        {
            var query = await GetQueryableAsync();

            return await query.CountAsync(x => x.OrderDate == date.Date, GetCancellationToken(cancellationToken));
        }

        /// <summary>
        /// bkz. REST-209 - PurchaseOrder IMultiOrganizationUnit uyguladığından ambient global filtre
        /// yalnızca o anki (current) OU'yu görür; burada AÇIKÇA verilen (muhtemelen ambient'ten
        /// farklı) bir OU sorgulanması gerektiğinden filtre bilinçli olarak devre dışı bırakılır
        /// (bkz. OrderManager.GetProductCostAsync - aynı desen).
        /// </summary>
        public async Task<int> GetCountByOrganizationUnitAsync(Guid organizationUnitId, int? status = null, CancellationToken cancellationToken = default)
        {
            using (_dataFilter.Disable<IMultiOrganizationUnit>())
            {
                var query = await GetQueryableAsync();

                query = query.Where(x => x.OrganizationUnitId == organizationUnitId);

                if (status.HasValue)
                {
                    query = query.Where(x => (int)x.Status == status.Value);
                }

                return await query.CountAsync(GetCancellationToken(cancellationToken));
            }
        }

        private async Task<IQueryable<PurchaseOrder>> ApplyFilterAsync(
            Guid? supplierId,
            int? status,
            string? filter,
            DateTime? fromDate,
            DateTime? toDate)
        {
            var query = await GetQueryableAsync();

            if (supplierId.HasValue)
            {
                query = query.Where(x => x.SupplierId == supplierId.Value);
            }

            if (status.HasValue)
            {
                query = query.Where(x => (int)x.Status == status.Value);
            }

            if (!string.IsNullOrWhiteSpace(filter))
            {
                query = query.Where(x => x.OrderNumber.Contains(filter));
            }

            if (fromDate.HasValue)
            {
                query = query.Where(x => x.OrderDate >= fromDate.Value.Date);
            }

            if (toDate.HasValue)
            {
                query = query.Where(x => x.OrderDate < toDate.Value.Date.AddDays(1));
            }

            return query;
        }
    }
}
