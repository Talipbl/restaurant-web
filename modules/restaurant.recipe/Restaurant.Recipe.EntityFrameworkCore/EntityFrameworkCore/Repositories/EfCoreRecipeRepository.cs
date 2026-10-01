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
    public class EfCoreRecipeRepository : EfCoreRepository<RecipeDbContext, Recipe, Guid>, IRecipeRepository
    {
        public EfCoreRecipeRepository(IDbContextProvider<RecipeDbContext> dbContextProvider)
            : base(dbContextProvider)
        {
        }

        public async Task<List<Recipe>> GetListAsync(
            Guid? productVariantId = null,
            bool? isActive = null,
            Guid? organizationUnitId = null,
            string? filter = null,
            int skipCount = 0,
            int maxResultCount = int.MaxValue,
            CancellationToken cancellationToken = default)
        {
            var query = await ApplyFilterAsync(productVariantId, isActive, organizationUnitId, filter);

            return await query
                .OrderBy(r => r.CreationTime)
                .Skip(skipCount)
                .Take(maxResultCount)
                .ToListAsync(GetCancellationToken(cancellationToken));
        }

        public async Task<long> GetCountAsync(
            Guid? productVariantId = null,
            bool? isActive = null,
            Guid? organizationUnitId = null,
            string? filter = null,
            CancellationToken cancellationToken = default)
        {
            var query = await ApplyFilterAsync(productVariantId, isActive, organizationUnitId, filter);

            return await query.LongCountAsync(GetCancellationToken(cancellationToken));
        }

        public async Task<List<Recipe>> GetListByIngredientDefinitionIdAsync(
            Guid ingredientDefinitionId,
            bool? isActive = null,
            Guid? organizationUnitId = null,
            CancellationToken cancellationToken = default)
        {
            var query = await ApplyFilterAsync(
                productVariantId: null,
                isActive: isActive,
                organizationUnitId: organizationUnitId,
                filter: null,
                ingredientDefinitionId: ingredientDefinitionId);

            return await query.ToListAsync(GetCancellationToken(cancellationToken));
        }

        public async Task<List<Recipe>> GetListBySubRecipeIdAsync(
            Guid subRecipeId,
            CancellationToken cancellationToken = default)
        {
            var query = await GetQueryableAsync();

            return await query
                .Where(r => r.SubRecipes.Any(sr => sr.SubRecipeId == subRecipeId))
                .ToListAsync(GetCancellationToken(cancellationToken));
        }

        private async Task<IQueryable<Recipe>> ApplyFilterAsync(
            Guid? productVariantId,
            bool? isActive,
            Guid? organizationUnitId,
            string? filter,
            Guid? ingredientDefinitionId = null)
        {
            var query = await GetQueryableAsync();

            if (productVariantId.HasValue)
            {
                query = query.Where(r => r.OutputProductVariantId == productVariantId.Value);
            }

            if (isActive.HasValue)
            {
                query = query.Where(r => r.IsActive == isActive.Value);
            }

            if (organizationUnitId.HasValue)
            {
                // "Bu şubede kullanılabilir" = tenant geneli (OrganizationUnits koleksiyonu boş)
                // + tam olarak bu şubeyi içeren reçeteler.
                var ouId = organizationUnitId.Value;
                query = query.Where(r => !r.OrganizationUnits.Any() || r.OrganizationUnits.Any(x => x.OrganizationUnitId == ouId));
            }

            if (!string.IsNullOrWhiteSpace(filter))
            {
                query = query.Where(r => r.Name.Contains(filter));
            }

            if (ingredientDefinitionId.HasValue)
            {
                var definitionId = ingredientDefinitionId.Value;
                query = query.Where(r => r.Items.Any(i => i.IngredientDefinitionId == definitionId));
            }

            return query;
        }
    }
}
