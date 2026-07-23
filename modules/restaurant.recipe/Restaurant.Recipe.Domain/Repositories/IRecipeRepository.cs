using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Volo.Abp.Domain.Repositories;

namespace Restaurant.Recipes.Repositories
{
    public interface IRecipeRepository : IRepository<Recipe, Guid>
    {
        Task<List<Recipe>> GetListAsync(
            Guid? productId = null,
            bool? isActive = null,
            Guid? organizationUnitId = null,
            string? filter = null,
            int skipCount = 0,
            int maxResultCount = int.MaxValue,
            CancellationToken cancellationToken = default);

        Task<long> GetCountAsync(
            Guid? productId = null,
            bool? isActive = null,
            Guid? organizationUnitId = null,
            string? filter = null,
            CancellationToken cancellationToken = default);
    }
}
