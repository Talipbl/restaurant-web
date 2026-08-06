using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Restaurant.Inventory.Entities;
using Volo.Abp.Domain.Repositories;

namespace Restaurant.Inventory.Repositories
{
    /// <summary>bkz. IPurchaseOrderRepository - aynı desen.</summary>
    public interface IGoodsReceiptRepository : IRepository<GoodsReceipt, Guid>
    {
        Task<List<GoodsReceipt>> GetListAsync(
            Guid? purchaseOrderId = null,
            DateTime? fromDate = null,
            DateTime? toDate = null,
            string? sorting = null,
            int skipCount = 0,
            int maxResultCount = int.MaxValue,
            CancellationToken cancellationToken = default);

        Task<long> GetCountAsync(
            Guid? purchaseOrderId = null,
            DateTime? fromDate = null,
            DateTime? toDate = null,
            CancellationToken cancellationToken = default);
    }
}
