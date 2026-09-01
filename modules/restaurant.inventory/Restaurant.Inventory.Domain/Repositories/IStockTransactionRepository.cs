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
        /// Verilen ingredient'ler için, belirtilen tarih aralığında (startDate dahil, endDateExclusive hariç) ve tiplerden herhangi biri için toplam miktarı döner. Tipler boş ise tüm tipler dikkate alınır.
        /// </summary>
        Task<Dictionary<Guid, decimal>> GetSignedQuantitySumByIngredientAsync(
            IEnumerable<Guid> ingredientIds,
            IEnumerable<StockTransactionType> types,
            DateTime startDate,
            DateTime endDateExclusive,
            CancellationToken cancellationToken = default);

        /// <summary>
        /// Verilen ingredient'ler için, belirtilen tarihten itibaren en son yapılan işlemin zamanını döner. Eğer bir ingredient için işlem yoksa, o ingredient için sözlükte değer bulunmaz.
        /// </summary>
        Task<Dictionary<Guid, DateTime>> GetLatestActivityTimeByIngredientAsync(
            IEnumerable<Guid> ingredientIds,
            DateTime since,
            CancellationToken cancellationToken = default);
    }
}
