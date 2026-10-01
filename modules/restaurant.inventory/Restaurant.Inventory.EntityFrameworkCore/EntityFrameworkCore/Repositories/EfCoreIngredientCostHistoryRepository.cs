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
    public class EfCoreIngredientCostHistoryRepository : EfCoreRepository<InventoryDbContext, IngredientCostHistory, Guid>, IIngredientCostHistoryRepository
    {
        public EfCoreIngredientCostHistoryRepository(IDbContextProvider<InventoryDbContext> dbContextProvider)
            : base(dbContextProvider)
        {
        }

        public async Task<List<IngredientCostHistory>> GetListAsync(
            Guid organizationUnitId,
            DateTime fromDate,
            DateTime toDate,
            Guid? ingredientDefinitionId = null,
            CancellationToken cancellationToken = default)
        {
            var query = await GetQueryableAsync();

            query = query.Where(h =>
                h.OrganizationUnitId == organizationUnitId &&
                h.CreationTime >= fromDate &&
                h.CreationTime <= toDate);

            if (ingredientDefinitionId.HasValue)
            {
                query = query.Where(h => h.IngredientDefinitionId == ingredientDefinitionId.Value);
            }

            return await query
                .OrderBy(h => h.CreationTime)
                .ToListAsync(GetCancellationToken(cancellationToken));
        }
    }
}
