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
    public class EfCoreGoodsReceiptRepository : EfCoreRepository<InventoryDbContext, GoodsReceipt, Guid>, IGoodsReceiptRepository
    {
        public EfCoreGoodsReceiptRepository(IDbContextProvider<InventoryDbContext> dbContextProvider)
            : base(dbContextProvider)
        {
        }

        public async Task<List<GoodsReceipt>> GetListAsync(
            Guid? purchaseOrderId = null,
            DateTime? fromDate = null,
            DateTime? toDate = null,
            string? sorting = null,
            int skipCount = 0,
            int maxResultCount = int.MaxValue,
            CancellationToken cancellationToken = default)
        {
            var query = await ApplyFilterAsync(purchaseOrderId, fromDate, toDate);

            var sort = string.IsNullOrWhiteSpace(sorting) ? $"{nameof(GoodsReceipt.CreationTime)} DESC" : sorting;

            return await query
                .Include(x => x.Lines)
                .OrderBy(sort)
                .Skip(skipCount)
                .Take(maxResultCount)
                .ToListAsync(GetCancellationToken(cancellationToken));
        }

        public async Task<long> GetCountAsync(
            Guid? purchaseOrderId = null,
            DateTime? fromDate = null,
            DateTime? toDate = null,
            CancellationToken cancellationToken = default)
        {
            var query = await ApplyFilterAsync(purchaseOrderId, fromDate, toDate);

            return await query.LongCountAsync(GetCancellationToken(cancellationToken));
        }

        private async Task<IQueryable<GoodsReceipt>> ApplyFilterAsync(
            Guid? purchaseOrderId,
            DateTime? fromDate,
            DateTime? toDate)
        {
            var query = await GetQueryableAsync();

            if (purchaseOrderId.HasValue)
            {
                query = query.Where(x => x.PurchaseOrderId == purchaseOrderId.Value);
            }

            if (fromDate.HasValue)
            {
                query = query.Where(x => x.ReceiptDate >= fromDate.Value.Date);
            }

            if (toDate.HasValue)
            {
                query = query.Where(x => x.ReceiptDate < toDate.Value.Date.AddDays(1));
            }

            return query;
        }
    }
}
