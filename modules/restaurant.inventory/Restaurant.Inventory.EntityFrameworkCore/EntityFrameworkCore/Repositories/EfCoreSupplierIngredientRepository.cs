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
    public class EfCoreSupplierIngredientRepository : EfCoreRepository<InventoryDbContext, SupplierIngredient, Guid>, ISupplierIngredientRepository
    {
        public EfCoreSupplierIngredientRepository(IDbContextProvider<InventoryDbContext> dbContextProvider)
            : base(dbContextProvider)
        {
        }

        public async Task<List<SupplierIngredient>> GetListAsync(
            Guid? supplierId = null,
            Guid? ingredientDefinitionId = null,
            bool? isActive = null,
            string? sorting = null,
            int skipCount = 0,
            int maxResultCount = int.MaxValue,
            CancellationToken cancellationToken = default)
        {
            var query = await ApplyFilterAsync(supplierId, ingredientDefinitionId, isActive);

            query = !string.IsNullOrWhiteSpace(sorting)
                ? sorting switch
                {
                    "ValidFrom" => query.OrderBy(x => x.ValidFrom),
                    "ValidFrom DESC" => query.OrderByDescending(x => x.ValidFrom),
                    "UnitPrice" => query.OrderBy(x => x.UnitPrice),
                    "UnitPrice DESC" => query.OrderByDescending(x => x.UnitPrice),
                    "CreationTime" => query.OrderBy(x => x.CreationTime),
                    "CreationTime DESC" => query.OrderByDescending(x => x.CreationTime),
                    _ => query.OrderByDescending(x => x.ValidFrom)
                }
                : query.OrderByDescending(x => x.ValidFrom);

            return await query
                .Skip(skipCount)
                .Take(maxResultCount)
                .ToListAsync(GetCancellationToken(cancellationToken));
        }

        public async Task<long> GetCountAsync(
            Guid? supplierId = null,
            Guid? ingredientDefinitionId = null,
            bool? isActive = null,
            CancellationToken cancellationToken = default)
        {
            var query = await ApplyFilterAsync(supplierId, ingredientDefinitionId, isActive);

            return await query.LongCountAsync(GetCancellationToken(cancellationToken));
        }

        public async Task<List<SupplierIngredient>> GetOverlappingAsync(
            Guid supplierId,
            Guid ingredientDefinitionId,
            DateTime validFrom,
            DateTime? validTo,
            Guid? excludeId = null,
            CancellationToken cancellationToken = default)
        {
            var query = await GetQueryableAsync();

            query = query.Where(x =>
                x.SupplierId == supplierId &&
                x.IngredientDefinitionId == ingredientDefinitionId &&
                x.ValidFrom <= (validTo ?? DateTime.MaxValue) &&
                (x.ValidTo ?? DateTime.MaxValue) >= validFrom);

            if (excludeId.HasValue)
            {
                query = query.Where(x => x.Id != excludeId.Value);
            }

            return await query.ToListAsync(GetCancellationToken(cancellationToken));
        }

        public async Task<SupplierIngredient?> GetOpenEndedAsync(
            Guid supplierId,
            Guid ingredientDefinitionId,
            Guid? excludeId = null,
            CancellationToken cancellationToken = default)
        {
            var query = await GetQueryableAsync();

            query = query.Where(x =>
                x.SupplierId == supplierId &&
                x.IngredientDefinitionId == ingredientDefinitionId &&
                x.ValidTo == null);

            if (excludeId.HasValue)
            {
                query = query.Where(x => x.Id != excludeId.Value);
            }

            return await query
                .OrderByDescending(x => x.ValidFrom)
                .FirstOrDefaultAsync(GetCancellationToken(cancellationToken));
        }

        public async Task<List<SupplierIngredient>> GetCurrentAsync(
            Guid supplierId,
            Guid ingredientDefinitionId,
            DateTime asOfDate,
            CancellationToken cancellationToken = default)
        {
            var query = await GetQueryableAsync();

            return await query
                .Where(x =>
                    x.SupplierId == supplierId &&
                    x.IngredientDefinitionId == ingredientDefinitionId &&
                    x.IsActive &&
                    x.ValidFrom <= asOfDate &&
                    (x.ValidTo == null || x.ValidTo >= asOfDate))
                .ToListAsync(GetCancellationToken(cancellationToken));
        }

        public async Task<List<SupplierIngredient>> GetCurrentListForDefinitionAsync(
            Guid ingredientDefinitionId,
            DateTime asOfDate,
            CancellationToken cancellationToken = default)
        {
            var query = await GetQueryableAsync();

            return await query
                .Where(x =>
                    x.IngredientDefinitionId == ingredientDefinitionId &&
                    x.IsActive &&
                    x.ValidFrom <= asOfDate &&
                    (x.ValidTo == null || x.ValidTo >= asOfDate))
                .ToListAsync(GetCancellationToken(cancellationToken));
        }

        private async Task<IQueryable<SupplierIngredient>> ApplyFilterAsync(
            Guid? supplierId,
            Guid? ingredientDefinitionId,
            bool? isActive)
        {
            var query = await GetQueryableAsync();

            if (supplierId.HasValue)
            {
                query = query.Where(x => x.SupplierId == supplierId.Value);
            }

            if (ingredientDefinitionId.HasValue)
            {
                query = query.Where(x => x.IngredientDefinitionId == ingredientDefinitionId.Value);
            }

            if (isActive.HasValue)
            {
                query = query.Where(x => x.IsActive == isActive.Value);
            }

            return query;
        }
    }
}
