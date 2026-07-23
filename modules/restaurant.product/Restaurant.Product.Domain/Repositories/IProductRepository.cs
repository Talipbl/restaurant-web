using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Restaurant.Products.Entities;
using Volo.Abp.Domain.Repositories;

namespace Restaurant.Products.Repositories
{
    public interface IProductRepository : IRepository<Product, Guid>
    {
        Task<List<Product>> GetListAsync(
            List<Guid>? categoryIds = null,
            bool? isActive = null,
            bool? isAvailableInMenu = null,
            string? filter = null,
            Guid? organizationUnitId = null,
            string? sorting = null,
            int skipCount = 0,
            int maxResultCount = int.MaxValue,
            CancellationToken cancellationToken = default);

        Task<long> GetCountAsync(
            List<Guid>? categoryIds = null,
            bool? isActive = null,
            bool? isAvailableInMenu = null,
            string? filter = null,
            Guid? organizationUnitId = null,
            CancellationToken cancellationToken = default);

        Task<List<Product>> GetActiveListAsync(CancellationToken cancellationToken = default);
    }
}
