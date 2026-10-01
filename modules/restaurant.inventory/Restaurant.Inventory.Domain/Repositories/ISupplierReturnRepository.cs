using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Restaurant.Inventory.Entities;
using Volo.Abp.Domain.Repositories;

namespace Restaurant.Inventory.Repositories
{
    public interface ISupplierReturnRepository : IRepository<SupplierReturn, Guid>
    {
        Task<List<SupplierReturn>> GetListAsync(
            Guid? goodsReceiptId = null,
            Guid? supplierId = null,
            DateTime? fromDate = null,
            DateTime? toDate = null,
            string? sorting = null,
            int skipCount = 0,
            int maxResultCount = int.MaxValue,
            CancellationToken cancellationToken = default);

        Task<long> GetCountAsync(
            Guid? goodsReceiptId = null,
            Guid? supplierId = null,
            DateTime? fromDate = null,
            DateTime? toDate = null,
            CancellationToken cancellationToken = default);

        /// <summary>
        /// Belirli bir GoodsReceiptLineId için iade edilen toplam miktarı döndürür. Bu, iade edilen ürünlerin toplam miktarını hesaplamak için kullanılır.
        /// </summary>
        Task<decimal> GetReturnedQuantityByGoodsReceiptLineIdAsync(
            int goodsReceiptLineId,
            CancellationToken cancellationToken = default);

        /// <summary>
        /// Sipariş numarası üretiminde kullanılan, o anki şubede belirli bir tarihte oluşturulmuş iade sayısını verir.
        /// </summary>
        Task<int> GetCountForDateAsync(DateTime date, CancellationToken cancellationToken = default);

        /// <summary>
        /// Belirli bir tarih aralığındaki iade listesini döndürür. Bu, özet bilgileri oluşturmak için kullanılır.
        /// </summary>
        Task<List<SupplierReturn>> GetListForSummaryAsync(
            DateTime? fromDate,
            DateTime? toDate,
            CancellationToken cancellationToken = default);
    }
}
