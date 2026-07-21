using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Restaurant.Products.Entities;
using Volo.Abp.Domain.Repositories;

namespace Restaurant.Products.Repositories
{
    public interface IProductCategoryRepository : IRepository<ProductCategory, Guid>
    {
        Task<List<ProductCategory>> GetListAsync(
            Guid? parentCategoryId = null,
            bool? isActive = null,
            string? filter = null,
            int skipCount = 0,
            int maxResultCount = int.MaxValue,
            CancellationToken cancellationToken = default);

        Task<long> GetCountAsync(
            Guid? parentCategoryId = null,
            bool? isActive = null,
            string? filter = null,
            CancellationToken cancellationToken = default);

        Task<List<ProductCategory>> GetActiveListAsync(CancellationToken cancellationToken = default);
    }
}
