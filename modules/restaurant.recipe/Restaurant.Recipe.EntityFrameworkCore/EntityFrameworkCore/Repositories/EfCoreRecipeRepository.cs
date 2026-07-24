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
            Guid? productId = null,
            bool? isActive = null,
            Guid? organizationUnitId = null,
            string? filter = null,
            int skipCount = 0,
            int maxResultCount = int.MaxValue,
            CancellationToken cancellationToken = default)
        {
            var query = await ApplyFilterAsync(productId, isActive, organizationUnitId, filter);

            return await query
                .OrderBy(r => r.CreationTime)
                .Skip(skipCount)
                .Take(maxResultCount)
                .ToListAsync(GetCancellationToken(cancellationToken));
        }

        public async Task<long> GetCountAsync(
            Guid? productId = null,
            bool? isActive = null,
            Guid? organizationUnitId = null,
            string? filter = null,
            CancellationToken cancellationToken = default)
        {
            var query = await ApplyFilterAsync(productId, isActive, organizationUnitId, filter);

            return await query.LongCountAsync(GetCancellationToken(cancellationToken));
        }

        private async Task<IQueryable<Recipe>> ApplyFilterAsync(
            Guid? productId,
            bool? isActive,
            Guid? organizationUnitId,
            string? filter)
        {
            var query = await GetQueryableAsync();

            if (productId.HasValue)
            {
                query = query.Where(r => r.ProductId == productId.Value);
            }

            if (isActive.HasValue)
            {
                query = query.Where(r => r.IsActive == isActive.Value);
            }

            if (organizationUnitId.HasValue)
            {
                // "Bu şubede kullanılabilir" = tenant geneli + tam olarak bu şubeye özel.
                // Recipe.OrganizationUnitId non-nullable Guid - tenant geneli Guid.Empty ile temsil
                // ediliyor (bkz. Recipe ctor). "== null" EF Core'da "IS NULL" SQL'ine çevrilip
                // Guid.Empty'ye hiç eşleşmediğinden tenant geneli reçeteler bu filtreden hep
                // dışlanıyordu - Guid.Empty ile karşılaştırıyoruz.
                var ouId = organizationUnitId.Value;
                query = query.Where(r => r.OrganizationUnitId == Guid.Empty || r.OrganizationUnitId == ouId);
            }

            if (!string.IsNullOrWhiteSpace(filter))
            {
                query = query.Where(r => r.Name.Contains(filter));
            }

            return query;
        }
    }
}
