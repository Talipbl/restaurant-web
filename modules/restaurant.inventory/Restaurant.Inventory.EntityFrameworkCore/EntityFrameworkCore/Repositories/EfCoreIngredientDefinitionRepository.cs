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
    public class EfCoreIngredientDefinitionRepository : EfCoreRepository<InventoryDbContext, IngredientDefinition, Guid>, IIngredientDefinitionRepository
    {
        public EfCoreIngredientDefinitionRepository(IDbContextProvider<InventoryDbContext> dbContextProvider)
            : base(dbContextProvider)
        {
        }

        public override async Task<IQueryable<IngredientDefinition>> WithDetailsAsync()
        {
            return (await base.WithDetailsAsync()).Include(d => d.UnitConversions);
        }

        public async Task<List<IngredientDefinition>> GetLookupListAsync(CancellationToken cancellationToken = default)
        {
            var query = await GetQueryableAsync();

            return await query
                .OrderBy(d => d.Name)
                .ToListAsync(GetCancellationToken(cancellationToken));
        }
    }
}
