using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Restaurant.Inventory.Entities;
using Volo.Abp.Domain.Repositories;

namespace Restaurant.Inventory.Repositories
{
    public interface IStockTransactionRepository : IRepository<StockTransaction, Guid>
    {
        Task<List<StockTransaction>> GetListAsync(
            Guid? ingredientId = null,
            StockTransactionType? type = null,
            DateTime? startDate = null,
            DateTime? endDate = null,
            int skipCount = 0,
            int maxResultCount = int.MaxValue,
            CancellationToken cancellationToken = default);

        Task<long> GetCountAsync(
            Guid? ingredientId = null,
            StockTransactionType? type = null,
            DateTime? startDate = null,
            DateTime? endDate = null,
            CancellationToken cancellationToken = default);
    }
}
