using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Restaurant.Inventory.Entities;
using Volo.Abp.Domain.Repositories;

namespace Restaurant.Inventory.Repositories
{
    public interface IStockBatchRepository : IRepository<StockBatch, Guid>
    {
        /// <summary>
        /// Verilen ingredientId ve batchNumber ile eşleşen partiyi bulur. Eğer batchNumber null ise, SKT'si null olan partiyi bulur.
        /// </summary>
        Task<StockBatch?> FindAsync(
            Guid ingredientId,
            string? batchNumber,
            DateTime? expirationDate,
            CancellationToken cancellationToken = default);

        /// <summary>
        /// Verilen ingredientId için, SKT'si en yakın olan ve hâlâ kalan miktarı olan partileri FEFO (First Expired, First Out) sırasına göre getirir.
        /// </summary>
        Task<List<StockBatch>> GetFefoOrderedWithStockAsync(
            Guid ingredientId,
            CancellationToken cancellationToken = default);

        /// <summary>
        /// Verilen ingredientId için, SKT'si verilen tarih itibariyle geçmiş olan ve hâlâ kalan miktarı olan partileri getirir.
        /// </summary>
        Task<List<StockBatch>> GetExpiredWithStockAsync(
            Guid ingredientId,
            DateTime asOf,
            CancellationToken cancellationToken = default);

        /// <summary>
        /// Verilen organizationUnitId için, SKT'si verilen tarih itibariyle yaklaşan ve hâlâ kalan miktarı olan partileri getirir.
        /// </summary>
        Task<List<StockBatch>> GetExpiringAsync(
            Guid organizationUnitId,
            DateTime thresholdDateInclusive,
            CancellationToken cancellationToken = default);
    }
}
