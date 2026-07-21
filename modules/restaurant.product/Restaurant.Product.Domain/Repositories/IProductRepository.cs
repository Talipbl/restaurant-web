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
            Guid? categoryId = null,
            bool? isActive = null,
            bool? isAvailableInMenu = null,
            string? filter = null,
            string? sorting = null,
            int skipCount = 0,
            int maxResultCount = int.MaxValue,
            CancellationToken cancellationToken = default);

        Task<long> GetCountAsync(
            Guid? categoryId = null,
            bool? isActive = null,
            bool? isAvailableInMenu = null,
            string? filter = null,
            CancellationToken cancellationToken = default);

        Task<List<Product>> GetActiveListAsync(CancellationToken cancellationToken = default);
    }
}
