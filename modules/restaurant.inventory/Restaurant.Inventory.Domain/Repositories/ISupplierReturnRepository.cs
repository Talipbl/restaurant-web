using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Restaurant.Inventory.Entities;
using Volo.Abp.Domain.Repositories;

namespace Restaurant.Inventory.Repositories
{
    /// <summary>bkz. IGoodsReceiptRepository - aynı desen.</summary>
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
        /// bkz. REST-196 - verilen GoodsReceiptLine'a karşı DAHA ÖNCE yazılmış (bu veya başka
        /// belgelerdeki) tüm SupplierReturnLine'ların toplam miktarı. Miktar sınırı TEK belgeyle
        /// değil bu TOPLAMLA karşılaştırılır (birden fazla iade belgesi aynı kabul satırına karşı
        /// yazılabilir).
        /// </summary>
        Task<decimal> GetReturnedQuantityByGoodsReceiptLineIdAsync(
            int goodsReceiptLineId,
            CancellationToken cancellationToken = default);

        /// <summary>
        /// Belge numarası üretiminde kullanılan, belirli bir tarihte oluşturulmuş iade sayısı -
        /// bkz. IStockCountRepository/IPurchaseOrderRepository ile aynı desen: SupplierReturn
        /// IMultiOrganizationUnit uyguladığından ambient şube filtresi otomatik uygulanır, explicit
        /// bir organizationUnitId parametresi gerekmez.
        /// </summary>
        Task<int> GetCountForDateAsync(DateTime date, CancellationToken cancellationToken = default);

        /// <summary>bkz. SupplierReturnAppService.GetSummaryBySupplierAsync - tedarikçi bazlı toplam tutar/adet raporu.</summary>
        Task<List<SupplierReturn>> GetListForSummaryAsync(
            DateTime? fromDate,
            DateTime? toDate,
            CancellationToken cancellationToken = default);
    }
}
