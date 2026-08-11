using Microsoft.EntityFrameworkCore;
using Restaurant.Recipes.Repositories;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Volo.Abp.Domain.Repositories.EntityFrameworkCore;
using Volo.Abp.EntityFrameworkCore;

namespace Restaurant.Recipes.EntityFrameworkCore.Repositories
{
    public class EfCoreRecipeVersionRepository : EfCoreRepository<RecipeDbContext, RecipeVersion, Guid>, IRecipeVersionRepository
    {
        public EfCoreRecipeVersionRepository(IDbContextProvider<RecipeDbContext> dbContextProvider)
            : base(dbContextProvider)
        {
        }

        public async Task<List<RecipeVersion>> GetListByRecipeIdAsync(
            Guid recipeId,
            CancellationToken cancellationToken = default)
        {
            var query = await GetQueryableAsync();

            return await query
                .Where(v => v.RecipeId == recipeId)
                .OrderByDescending(v => v.VersionNumber)
                .ToListAsync(GetCancellationToken(cancellationToken));
        }

        public async Task<RecipeVersion?> FindValidAsync(
            Guid recipeId,
            DateTime asOf,
            CancellationToken cancellationToken = default)
        {
            var query = await GetQueryableAsync();

            return await query.FirstOrDefaultAsync(
                v => v.RecipeId == recipeId && v.ValidFrom <= asOf && asOf < v.ValidTo,
                GetCancellationToken(cancellationToken));
        }

        public async Task<RecipeVersion?> FindByVersionNumberAsync(
            Guid recipeId,
            int versionNumber,
            CancellationToken cancellationToken = default)
        {
            var query = await GetQueryableAsync();

            return await query.FirstOrDefaultAsync(
                v => v.RecipeId == recipeId && v.VersionNumber == versionNumber,
                GetCancellationToken(cancellationToken));
        }
    }
}
