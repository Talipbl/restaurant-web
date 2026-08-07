using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Restaurant.Inventory.Entities;
using Volo.Abp.Domain.Repositories;

namespace Restaurant.Inventory.Repositories
{
    /// <summary>bkz. IPurchaseOrderRepository - aynı desen.</summary>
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

        /// <summary>Sayım numarası üretiminde kullanılan, o anki şubede belirli bir tarihte oluşturulmuş sayım sayısı.</summary>
        Task<int> GetCountForDateAsync(DateTime date, CancellationToken cancellationToken = default);

        /// <summary>
        /// Ambient şubede Taslak veya Sayımda durumunda (açık) bir oturum var mı (bkz. REST-165 -
        /// aynı şubede aynı anda birden fazla açık oturum olamaz, kapsamları çakışabilir).
        /// </summary>
        Task<bool> HasOpenSessionAsync(CancellationToken cancellationToken = default);
    }
}
