using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Restaurant.Products.Entities;
using Restaurant.Products.Repositories;
using Volo.Abp.Domain.Repositories.EntityFrameworkCore;
using Volo.Abp.EntityFrameworkCore;

namespace Restaurant.Products.EntityFrameworkCore.Repositories
{
    public class EfCoreProductRepository : EfCoreRepository<ProductDbContext, Product, Guid>, IProductRepository
    {
        public EfCoreProductRepository(IDbContextProvider<ProductDbContext> dbContextProvider)
            : base(dbContextProvider)
        {
        }

        public async Task<List<Product>> GetListAsync(
            Guid? categoryId = null,
            bool? isActive = null,
            bool? isAvailableInMenu = null,
            string? filter = null,
            string? sorting = null,
            int skipCount = 0,
            int maxResultCount = int.MaxValue,
            CancellationToken cancellationToken = default)
        {
            var query = await ApplyFilterAsync(categoryId, isActive, isAvailableInMenu, filter);

            query = !string.IsNullOrWhiteSpace(sorting)
                ? sorting switch
                {
                    "Name" => query.OrderBy(p => p.Name),
                    "Name DESC" => query.OrderByDescending(p => p.Name),
                    "Price" => query.OrderBy(p => p.Price),
                    "Price DESC" => query.OrderByDescending(p => p.Price),
                    _ => query.OrderBy(p => p.DisplayOrder).ThenBy(p => p.Name)
                }
                : query.OrderBy(p => p.DisplayOrder).ThenBy(p => p.Name);

            return await query
                .Skip(skipCount)
                .Take(maxResultCount)
                .ToListAsync(GetCancellationToken(cancellationToken));
        }

        public async Task<long> GetCountAsync(
            Guid? categoryId = null,
            bool? isActive = null,
            bool? isAvailableInMenu = null,
            string? filter = null,
            CancellationToken cancellationToken = default)
        {
            var query = await ApplyFilterAsync(categoryId, isActive, isAvailableInMenu, filter);

            return await query.LongCountAsync(GetCancellationToken(cancellationToken));
        }

        public async Task<List<Product>> GetActiveListAsync(CancellationToken cancellationToken = default)
        {
            var query = await GetQueryableAsync();

            return await query
                .Where(p => p.IsActive)
                .OrderBy(p => p.Name)
                .ToListAsync(GetCancellationToken(cancellationToken));
        }

        private async Task<IQueryable<Product>> ApplyFilterAsync(
            Guid? categoryId,
            bool? isActive,
            bool? isAvailableInMenu,
            string? filter)
        {
            var query = await GetQueryableAsync();

            if (categoryId.HasValue)
            {
                query = query.Where(p => p.CategoryId == categoryId.Value);
            }

            if (isActive.HasValue)
            {
                query = query.Where(p => p.IsActive == isActive.Value);
            }

            if (isAvailableInMenu.HasValue)
            {
                query = query.Where(p => p.IsAvailableInMenu == isAvailableInMenu.Value);
            }

            if (!string.IsNullOrWhiteSpace(filter))
            {
                query = query.Where(p =>
                    p.Name.Contains(filter) ||
                    p.Code.Contains(filter));
            }

            return query;
        }
    }
}
