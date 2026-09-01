using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Restaurant.Inventory.Entities;
using Volo.Abp.Domain.Repositories;

namespace Restaurant.Inventory.Repositories
{
    /// <summary>
    /// StockTransfer için görünürlük, kaynak veya hedef şube eşleşmesine göre açıkça sorgulanır.
    /// </summary>
    public interface IStockTransferRepository : IRepository<StockTransfer, Guid>
    {
        Task<List<StockTransfer>> GetListAsync(
            Guid organizationUnitId,
            int? status = null,
            DateTime? fromDate = null,
            DateTime? toDate = null,
            string? sorting = null,
            int skipCount = 0,
            int maxResultCount = int.MaxValue,
            CancellationToken cancellationToken = default);

        Task<long> GetCountAsync(
            Guid organizationUnitId,
            int? status = null,
            DateTime? fromDate = null,
            DateTime? toDate = null,
            CancellationToken cancellationToken = default);

        /// <summary>Transfer numarası üretiminde kullanılan, kaynak şubede belirli bir tarihte oluşturulmuş transfer sayısı.</summary>
        Task<int> GetCountForDateAsync(Guid sourceOrganizationUnitId, DateTime date, CancellationToken cancellationToken = default);

        /// <summary>
        /// Bu şubeye gelen ve henüz teslim alınmamış transfer sayısı.
        /// </summary>
        Task<int> GetIncomingInTransitCountAsync(Guid destinationOrganizationUnitId, CancellationToken cancellationToken = default);
    }
}
