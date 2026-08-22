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
    public class EfCoreSupplierReturnRepository : EfCoreRepository<InventoryDbContext, SupplierReturn, Guid>, ISupplierReturnRepository
    {
        public EfCoreSupplierReturnRepository(IDbContextProvider<InventoryDbContext> dbContextProvider)
            : base(dbContextProvider)
        {
        }

        public async Task<List<SupplierReturn>> GetListAsync(
            Guid? goodsReceiptId = null,
            Guid? supplierId = null,
            DateTime? fromDate = null,
            DateTime? toDate = null,
            string? sorting = null,
            int skipCount = 0,
            int maxResultCount = int.MaxValue,
            CancellationToken cancellationToken = default)
        {
            var query = await ApplyFilterAsync(goodsReceiptId, supplierId, fromDate, toDate);

            var sort = string.IsNullOrWhiteSpace(sorting) ? $"{nameof(SupplierReturn.CreationTime)} DESC" : sorting;

            return await query
                .Include(x => x.Lines)
                .OrderBy(sort)
                .Skip(skipCount)
                .Take(maxResultCount)
                .ToListAsync(GetCancellationToken(cancellationToken));
        }

        public async Task<long> GetCountAsync(
            Guid? goodsReceiptId = null,
            Guid? supplierId = null,
            DateTime? fromDate = null,
            DateTime? toDate = null,
            CancellationToken cancellationToken = default)
        {
            var query = await ApplyFilterAsync(goodsReceiptId, supplierId, fromDate, toDate);

            return await query.LongCountAsync(GetCancellationToken(cancellationToken));
        }

        public async Task<decimal> GetReturnedQuantityByGoodsReceiptLineIdAsync(
            int goodsReceiptLineId,
            CancellationToken cancellationToken = default)
        {
            var query = await GetQueryableAsync();

            return await query
                .SelectMany(x => x.Lines)
                .Where(l => l.GoodsReceiptLineId == goodsReceiptLineId)
                .SumAsync(l => (decimal?)l.Quantity, GetCancellationToken(cancellationToken)) ?? 0;
        }

        public async Task<int> GetCountForDateAsync(DateTime date, CancellationToken cancellationToken = default)
        {
            var query = await GetQueryableAsync();

            return await query.CountAsync(x => x.ReturnDate == date.Date, GetCancellationToken(cancellationToken));
        }

        public async Task<List<SupplierReturn>> GetListForSummaryAsync(
            DateTime? fromDate,
            DateTime? toDate,
            CancellationToken cancellationToken = default)
        {
            var query = await ApplyFilterAsync(goodsReceiptId: null, supplierId: null, fromDate, toDate);

            return await query
                .Include(x => x.Lines)
                .ToListAsync(GetCancellationToken(cancellationToken));
        }

        private async Task<IQueryable<SupplierReturn>> ApplyFilterAsync(
            Guid? goodsReceiptId,
            Guid? supplierId,
            DateTime? fromDate,
            DateTime? toDate)
        {
            var query = await GetQueryableAsync();

            if (goodsReceiptId.HasValue)
            {
                query = query.Where(x => x.GoodsReceiptId == goodsReceiptId.Value);
            }

            if (supplierId.HasValue)
            {
                query = query.Where(x => x.SupplierId == supplierId.Value);
            }

            if (fromDate.HasValue)
            {
                query = query.Where(x => x.ReturnDate >= fromDate.Value.Date);
            }

            if (toDate.HasValue)
            {
                query = query.Where(x => x.ReturnDate < toDate.Value.Date.AddDays(1));
            }

            return query;
        }
    }
}
