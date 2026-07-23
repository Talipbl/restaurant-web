using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Restaurant.Inventory.Entities;
using Volo.Abp.Domain.Repositories;

namespace Restaurant.Inventory.Repositories
{
    public interface ISupplierRepository : IRepository<Supplier, Guid>
    {
        Task<List<Supplier>> GetListAsync(
            bool? isActive = null,
            string? filter = null,
            string? title = null,
            string? code = null,
            string? identityNumber = null,
            string? sorting = null,
            int skipCount = 0,
            int maxResultCount = int.MaxValue,
            CancellationToken cancellationToken = default);

        Task<long> GetCountAsync(
            bool? isActive = null,
            string? filter = null,
            string? title = null,
            string? code = null,
            string? identityNumber = null,
            CancellationToken cancellationToken = default);

        Task<List<Supplier>> GetActiveListAsync(CancellationToken cancellationToken = default);
    }
}
