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
    public class EfCoreIngredientRepository : EfCoreRepository<InventoryDbContext, Ingredient, Guid>, IIngredientRepository
    {
        public EfCoreIngredientRepository(IDbContextProvider<InventoryDbContext> dbContextProvider)
            : base(dbContextProvider)
        {
        }

        public async Task<List<IngredientWithDefinition>> GetListWithDefinitionAsync(
            bool? isActive = null,
            bool? isBelowReorderPoint = null,
            Guid? preferredSupplierId = null,
            string? filter = null,
            string? sorting = null,
            int skipCount = 0,
            int maxResultCount = int.MaxValue,
            CancellationToken cancellationToken = default)
        {
            var query = await ApplyFilterAsync(isActive, isBelowReorderPoint, preferredSupplierId, filter);

            query = !string.IsNullOrWhiteSpace(sorting)
                ? sorting switch
                {
                    "Name" => query.OrderBy(x => x.Definition.Name),
                    "Name DESC" => query.OrderByDescending(x => x.Definition.Name),
                    "Code" => query.OrderBy(x => x.Definition.Code),
                    "CurrentStock" => query.OrderBy(x => x.Ingredient.CurrentStock),
                    "CurrentStock DESC" => query.OrderByDescending(x => x.Ingredient.CurrentStock),
                    _ => query.OrderBy(x => x.Definition.Name)
                }
                : query.OrderBy(x => x.Definition.Name);

            var results = await query
                .Skip(skipCount)
                .Take(maxResultCount)
                .ToListAsync(GetCancellationToken(cancellationToken));

            return results
                .Select(x => new IngredientWithDefinition(x.Ingredient, x.Definition))
                .ToList();
        }

        public async Task<long> GetCountWithDefinitionAsync(
            bool? isActive = null,
            bool? isBelowReorderPoint = null,
            Guid? preferredSupplierId = null,
            string? filter = null,
            CancellationToken cancellationToken = default)
        {
            var query = await ApplyFilterAsync(isActive, isBelowReorderPoint, preferredSupplierId, filter);

            return await query.LongCountAsync(GetCancellationToken(cancellationToken));
        }

        public async Task<List<IngredientWithDefinition>> GetActiveListWithDefinitionAsync(CancellationToken cancellationToken = default)
        {
            var dbContext = await GetDbContextAsync();

            var results = await (
                from i in dbContext.Ingredients
                where i.IsActive
                join d in dbContext.IngredientDefinitions.Include(x => x.UnitConversions) on i.IngredientDefinitionId equals d.Id
                orderby d.Name
                select new { Ingredient = i, Definition = d })
                .ToListAsync(GetCancellationToken(cancellationToken));

            return results
                .Select(x => new IngredientWithDefinition(x.Ingredient, x.Definition))
                .ToList();
        }

        public async Task<List<IngredientWithDefinition>> GetListWithDefinitionByIdsAsync(IEnumerable<Guid> ingredientIds, CancellationToken cancellationToken = default)
        {
            var ids = ingredientIds.ToList();

            if (ids.Count == 0)
            {
                return new List<IngredientWithDefinition>();
            }

            var dbContext = await GetDbContextAsync();

            var results = await (
                from i in dbContext.Ingredients
                where ids.Contains(i.Id)
                join d in dbContext.IngredientDefinitions.Include(x => x.UnitConversions) on i.IngredientDefinitionId equals d.Id
                select new { Ingredient = i, Definition = d })
                .ToListAsync(GetCancellationToken(cancellationToken));

            return results
                .Select(x => new IngredientWithDefinition(x.Ingredient, x.Definition))
                .ToList();
        }

        public async Task<List<string>> GetDefinitionNamesAsync(IEnumerable<Guid> ingredientIds, CancellationToken cancellationToken = default)
        {
            var ids = ingredientIds.ToList();
            var dbContext = await GetDbContextAsync();

            return await (
                from i in dbContext.Ingredients
                where ids.Contains(i.Id)
                join d in dbContext.IngredientDefinitions on i.IngredientDefinitionId equals d.Id
                select d.Name)
                .ToListAsync(GetCancellationToken(cancellationToken));
        }

        private async Task<IQueryable<JoinedRow>> ApplyFilterAsync(
            bool? isActive,
            bool? isBelowReorderPoint,
            Guid? preferredSupplierId,
            string? filter)
        {
            var dbContext = await GetDbContextAsync();

            var query =
                from i in dbContext.Ingredients
                join d in dbContext.IngredientDefinitions.Include(x => x.UnitConversions) on i.IngredientDefinitionId equals d.Id
                select new JoinedRow { Ingredient = i, Definition = d };

            if (isActive.HasValue)
            {
                query = query.Where(x => x.Ingredient.IsActive == isActive.Value);
            }

            if (isBelowReorderPoint.HasValue && isBelowReorderPoint.Value)
            {
                query = query.Where(x => x.Ingredient.CurrentStock <= x.Ingredient.ReorderPoint);
            }

            if (preferredSupplierId.HasValue)
            {
                query = query.Where(x => x.Ingredient.PreferredSupplierId == preferredSupplierId.Value);
            }

            if (!string.IsNullOrWhiteSpace(filter))
            {
                query = query.Where(x =>
                    x.Definition.Name.Contains(filter) ||
                    x.Definition.Code.Contains(filter));
            }

            return query;
        }

        private class JoinedRow
        {
            public Ingredient Ingredient { get; set; } = null!;
            public IngredientDefinition Definition { get; set; } = null!;
        }
    }
}
