using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Restaurant.Inventory.Entities;
using Volo.Abp.Domain.Repositories;

namespace Restaurant.Inventory.Repositories
{
    public interface IIngredientDefinitionRepository : IRepository<IngredientDefinition, Guid>
    {
        Task<List<IngredientDefinition>> GetLookupListAsync(CancellationToken cancellationToken = default);
    }
}
