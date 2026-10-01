using System;
using System.Collections.Generic;
using System.Linq;
using System.Linq.Dynamic.Core;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Restaurant.Order.Repositories;
using Volo.Abp.Domain.Repositories.EntityFrameworkCore;
using Volo.Abp.EntityFrameworkCore;
using OrderEntity = Restaurant.Order.Entities.Order;

namespace Restaurant.Order.EntityFrameworkCore.Repositories
{
    public class EfCoreOrderRepository : EfCoreRepository<OrderDbContext, OrderEntity, Guid>, IOrderRepository
    {
        public EfCoreOrderRepository(IDbContextProvider<OrderDbContext> dbContextProvider)
            : base(dbContextProvider)
        {
        }

        public override async Task<IQueryable<OrderEntity>> WithDetailsAsync()
        {
            return (await base.WithDetailsAsync()).Include(x => x.Payments);
        }

        public async Task<List<OrderEntity>> GetListAsync(
            int? status = null,
            int? serviceType = null,
            string? filter = null,
            DateTime? fromDate = null,
            DateTime? toDate = null,
            string? sorting = null,
            int skipCount = 0,
            int maxResultCount = int.MaxValue,
            CancellationToken cancellationToken = default)
        {
            var query = await ApplyFilterAsync(status, serviceType, filter, fromDate, toDate);

            var sort = string.IsNullOrWhiteSpace(sorting) ? $"{nameof(OrderEntity.CreationTime)} DESC" : sorting;

            return await query
                // Payment, REST-217'den beri ayrı bir entity/navigation'dır. Açık sipariş
                // listesindeki bakiye ve POS tahsilat makbuzu bu koleksiyonla hesaplanır.
                .Include(x => x.Payments)
                .OrderBy(sort)
                .Skip(skipCount)
                .Take(maxResultCount)
                .ToListAsync(GetCancellationToken(cancellationToken));
        }

        public async Task<long> GetCountAsync(
            int? status = null,
            int? serviceType = null,
            string? filter = null,
            DateTime? fromDate = null,
            DateTime? toDate = null,
            CancellationToken cancellationToken = default)
        {
            var query = await ApplyFilterAsync(status, serviceType, filter, fromDate, toDate);

            return await query.LongCountAsync(GetCancellationToken(cancellationToken));
        }

        private async Task<IQueryable<OrderEntity>> ApplyFilterAsync(
            int? status,
            int? serviceType,
            string? filter,
            DateTime? fromDate,
            DateTime? toDate)
        {
            var query = await GetQueryableAsync();

            if (status.HasValue)
            {
                query = query.Where(x => (int)x.Status == status.Value);
            }

            if (serviceType.HasValue)
            {
                query = query.Where(x => (int)x.ServiceType == serviceType.Value);
            }

            if (!string.IsNullOrWhiteSpace(filter))
            {
                query = query.Where(x => x.OrderNumber.Contains(filter));
            }

            if (fromDate.HasValue)
            {
                query = query.Where(x => x.CreationTime >= fromDate.Value.Date);
            }

            if (toDate.HasValue)
            {
                query = query.Where(x => x.CreationTime < toDate.Value.Date.AddDays(1));
            }

            return query;
        }
    }
}
