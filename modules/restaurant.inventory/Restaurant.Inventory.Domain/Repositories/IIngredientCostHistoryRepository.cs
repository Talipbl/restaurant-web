using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Restaurant.Inventory.Entities;
using Volo.Abp.Domain.Repositories;

namespace Restaurant.Inventory.Repositories
{
    public interface IIngredientCostHistoryRepository : IRepository<IngredientCostHistory, Guid>
    {
        Task<List<IngredientCostHistory>> GetListAsync(
            Guid organizationUnitId,
            DateTime fromDate,
            DateTime toDate,
            Guid? ingredientDefinitionId = null,
            CancellationToken cancellationToken = default);
    }
}
