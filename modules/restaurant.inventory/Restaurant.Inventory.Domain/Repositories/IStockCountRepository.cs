using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Restaurant.Inventory.Entities;
using Volo.Abp.Domain.Repositories;

namespace Restaurant.Inventory.Repositories
{
    public interface IStockCountRepository : IRepository<StockCount, Guid>
    {
        Task<List<StockCount>> GetListAsync(
            int? status = null,
            DateTime? fromDate = null,
            DateTime? toDate = null,
            string? sorting = null,
            int skipCount = 0,
            int maxResultCount = int.MaxValue,
            CancellationToken cancellationToken = default);

        Task<long> GetCountAsync(
            int? status = null,
            DateTime? fromDate = null,
            DateTime? toDate = null,
            CancellationToken cancellationToken = default);

        /// <summary>
        /// Sipariş numarası üretiminde kullanılan, o anki şubede belirli bir tarihte oluşturulmuş sayım sayısını verir.
        /// </summary>
        Task<int> GetCountForDateAsync(DateTime date, CancellationToken cancellationToken = default);

        Task<bool> HasOpenSessionAsync(CancellationToken cancellationToken = default);
    }
}
