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

        /// <summary>
        /// Verilen ingredient'ler için, belirtilen tiplerdeki hareketlerin İŞARETLİ (mutlak değer
        /// DEĞİL) miktar toplamını, ingredient bazında döner (bkz. REST-161 - tüketim hızı hesabı).
        /// Hiç hareketi olmayan bir ingredient sonuç sözlüğünde YER ALMAZ - çağıran taraf eksik
        /// anahtarları 0 olarak ele almalıdır.
        /// </summary>
        Task<Dictionary<Guid, decimal>> GetSignedQuantitySumByIngredientAsync(
            IEnumerable<Guid> ingredientIds,
            IEnumerable<StockTransactionType> types,
            DateTime startDate,
            DateTime endDateExclusive,
            CancellationToken cancellationToken = default);

        /// <summary>
        /// Verilen ingredient'lerden, belirtilen andan SONRA (tip fark etmeksizin) en az bir stok
        /// hareketi olanların ID'lerini döner (bkz. REST-167 - sayım onay ekranı, StockCount.
        /// SnapshotTime'dan sonra oluşan hareketler için uyarı gösterir, engellemez).
        /// </summary>
        Task<List<Guid>> GetIngredientIdsWithActivitySinceAsync(
            IEnumerable<Guid> ingredientIds,
            DateTime since,
            CancellationToken cancellationToken = default);
    }
}
