using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Restaurant.Order.Entities;
using Volo.Abp.Domain.Repositories;

namespace Restaurant.Order.Repositories
{
    public interface ITableRepository : IRepository<Table, Guid>
    {
        Task<List<Table>> GetListAsync(
            bool? isOccupied = null,
            string? filter = null,
            string? sorting = null,
            int skipCount = 0,
            int maxResultCount = int.MaxValue,
            CancellationToken cancellationToken = default);

        Task<long> GetCountAsync(
            bool? isOccupied = null,
            string? filter = null,
            CancellationToken cancellationToken = default);
    }
}
