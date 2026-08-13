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
        /// Bir ingredient için, verilen parti no + SKT'ye (ikisi de null ise izlenmeyen kovaya)
        /// tam eşleşen partiyi bulur (bkz. InventoryManager.GetOrCreateBatchAsync - alış/mal
        /// kabulde aynı parti tekrar geldiğinde YENİ satır açmak yerine mevcut olanı büyütür).
        /// </summary>
        Task<StockBatch?> FindAsync(
            Guid ingredientId,
            string? batchNumber,
            DateTime? expirationDate,
            CancellationToken cancellationToken = default);

        /// <summary>
        /// FEFO tüketim sırası: kalan miktarı (Quantity > 0) olan partiler, SKT'si dolu olanlar
        /// ARTAN tarihle ÖNCE, izlenmeyen kova (SKT null) EN SONA gelecek şekilde.
        /// </summary>
        Task<List<StockBatch>> GetFefoOrderedWithStockAsync(
            Guid ingredientId,
            CancellationToken cancellationToken = default);

        /// <summary>Süresi geçmiş (asOf'tan ÖNCE) ve hâlâ kalan miktarı olan partiler (bkz. sweep-to-waste).</summary>
        Task<List<StockBatch>> GetExpiredWithStockAsync(
            Guid ingredientId,
            DateTime asOf,
            CancellationToken cancellationToken = default);

        /// <summary>
        /// Bir şubede, SKT'si verilen eşik tarihine kadar (dahil) olan ve kalan miktarı olan tüm
        /// partiler - "yaklaşan/geçen SKT" uyarı listesi için (bkz. REST-176). Süresi zaten geçmiş
        /// ama henüz bir tüketim tetiklememiş (dolayısıyla sweep'in henüz dokunmadığı) partiler de
        /// bilinçli olarak dahildir - bu liste salt görünürlük amaçlıdır.
        /// </summary>
        Task<List<StockBatch>> GetExpiringAsync(
            Guid organizationUnitId,
            DateTime thresholdDateInclusive,
            CancellationToken cancellationToken = default);
    }
}
