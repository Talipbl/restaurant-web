using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Restaurant.Inventory.Entities;
using Restaurant.Inventory.Repositories;
using Volo.Abp.Domain.Repositories.EntityFrameworkCore;
using Volo.Abp.EntityFrameworkCore;

namespace Restaurant.Inventory.EntityFrameworkCore.Repositories
{
    public class EfCoreSupplierRepository : EfCoreRepository<InventoryDbContext, Supplier, Guid>, ISupplierRepository
    {
        public EfCoreSupplierRepository(IDbContextProvider<InventoryDbContext> dbContextProvider)
            : base(dbContextProvider)
        {
        }

        public async Task<List<Supplier>> GetListAsync(
            bool? isActive = null,
            string? filter = null,
            string? title = null,
            string? code = null,
            string? identityNumber = null,
            string? sorting = null,
            int skipCount = 0,
            int maxResultCount = int.MaxValue,
            CancellationToken cancellationToken = default)
        {
            var query = await ApplyFilterAsync(isActive, filter, title, code, identityNumber);

            query = !string.IsNullOrWhiteSpace(sorting)
                ? sorting switch
                {
                    "Title" => query.OrderBy(x => x.Title),
                    "Title DESC" => query.OrderByDescending(x => x.Title),
                    "Code" => query.OrderBy(x => x.Code),
                    "Code DESC" => query.OrderByDescending(x => x.Code),
                    "CreationTime" => query.OrderBy(x => x.CreationTime),
                    "CreationTime DESC" => query.OrderByDescending(x => x.CreationTime),
                    _ => query.OrderBy(x => x.Title)
                }
                : query.OrderBy(x => x.Title);

            return await query
                .Skip(skipCount)
                .Take(maxResultCount)
                .ToListAsync(GetCancellationToken(cancellationToken));
        }

        public async Task<long> GetCountAsync(
            bool? isActive = null,
            string? filter = null,
            string? title = null,
            string? code = null,
            string? identityNumber = null,
            CancellationToken cancellationToken = default)
        {
            var query = await ApplyFilterAsync(isActive, filter, title, code, identityNumber);

            return await query.LongCountAsync(GetCancellationToken(cancellationToken));
        }

        public async Task<List<Supplier>> GetActiveListAsync(CancellationToken cancellationToken = default)
        {
            var query = await GetQueryableAsync();

            return await query
                .Where(x => x.IsActive)
                .OrderBy(x => x.Title)
                .ToListAsync(GetCancellationToken(cancellationToken));
        }

        private async Task<IQueryable<Supplier>> ApplyFilterAsync(
            bool? isActive,
            string? filter,
            string? title,
            string? code,
            string? identityNumber)
        {
            var query = await GetQueryableAsync();

            if (isActive.HasValue)
            {
                query = query.Where(x => x.IsActive == isActive.Value);
            }

            if (!string.IsNullOrWhiteSpace(filter))
            {
                query = query.Where(x =>
                    x.Title.Contains(filter) ||
                    x.Code.Contains(filter) ||
                    x.IdentityNumber.Contains(filter));
            }

            if (!string.IsNullOrWhiteSpace(title))
            {
                query = query.Where(x => x.Title.Contains(title));
            }

            if (!string.IsNullOrWhiteSpace(code))
            {
                query = query.Where(x => x.Code.Contains(code));
            }

            if (!string.IsNullOrWhiteSpace(identityNumber))
            {
                query = query.Where(x => x.IdentityNumber.Contains(identityNumber));
            }

            return query;
        }
    }
}
