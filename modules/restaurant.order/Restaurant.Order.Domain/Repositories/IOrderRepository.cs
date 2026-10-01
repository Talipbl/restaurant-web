using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Volo.Abp.Domain.Repositories;
using OrderEntity = Restaurant.Order.Entities.Order;

namespace Restaurant.Order.Repositories
{
    /// <summary>
    /// Restaurant.Inventory.Repositories.IStockTransactionRepository ile aynı desen: filtreleme/
    /// sıralama/sayfalama içeren queryable mantığı AppService'ten buraya taşındı.
    /// </summary>
    public interface IOrderRepository : IRepository<OrderEntity, Guid>
    {
        Task<List<OrderEntity>> GetListAsync(
            int? status = null,
            int? serviceType = null,
            string? filter = null,
            DateTime? fromDate = null,
            DateTime? toDate = null,
            string? sorting = null,
            int skipCount = 0,
            int maxResultCount = int.MaxValue,
            CancellationToken cancellationToken = default);

        Task<long> GetCountAsync(
            int? status = null,
            int? serviceType = null,
            string? filter = null,
            DateTime? fromDate = null,
            DateTime? toDate = null,
            CancellationToken cancellationToken = default);
    }
}
