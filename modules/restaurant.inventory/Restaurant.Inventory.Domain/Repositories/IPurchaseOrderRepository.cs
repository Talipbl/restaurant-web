using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Restaurant.Inventory.Entities;
using Volo.Abp.Domain.Repositories;

namespace Restaurant.Inventory.Repositories
{
    public interface IPurchaseOrderRepository : IRepository<PurchaseOrder, Guid>
    {
        Task<List<PurchaseOrder>> GetListAsync(
            Guid? supplierId = null,
            int? status = null,
            string? filter = null,
            DateTime? fromDate = null,
            DateTime? toDate = null,
            string? sorting = null,
            int skipCount = 0,
            int maxResultCount = int.MaxValue,
            CancellationToken cancellationToken = default);

        Task<long> GetCountAsync(
            Guid? supplierId = null,
            int? status = null,
            string? filter = null,
            DateTime? fromDate = null,
            DateTime? toDate = null,
            CancellationToken cancellationToken = default);

        /// <summary>
        /// Sipariş numarası üretiminde kullanılan, o anki şubede belirli bir tarihte oluşturulmuş sipariş sayısını verir.
        /// </summary>
        Task<int> GetCountForDateAsync(DateTime date, CancellationToken cancellationToken = default);

        Task<int> GetCountByOrganizationUnitAsync(Guid organizationUnitId, int? status = null, CancellationToken cancellationToken = default);
    }
}
