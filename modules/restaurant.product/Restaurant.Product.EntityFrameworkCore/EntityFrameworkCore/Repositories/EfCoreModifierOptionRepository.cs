using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Restaurant.Products.Entities;
using Restaurant.Products.Repositories;
using Volo.Abp.Domain.Repositories.EntityFrameworkCore;
using Volo.Abp.EntityFrameworkCore;

namespace Restaurant.Products.EntityFrameworkCore.Repositories
{
    public class EfCoreModifierOptionRepository
        : EfCoreRepository<ProductDbContext, ModifierOption, System.Guid>, IModifierOptionRepository
    {
        public EfCoreModifierOptionRepository(IDbContextProvider<ProductDbContext> dbContextProvider)
            : base(dbContextProvider)
        {
        }

        public async Task ReplaceIngredientDeltasAsync(
            ModifierOption option,
            IEnumerable<ModifierIngredientDelta> ingredientDeltas,
            CancellationToken cancellationToken = default)
        {
            var dbContext = await GetDbContextAsync();
            var currentDeltas = option.IngredientDeltas.ToList();

            if (currentDeltas.Count > 0)
            {
                dbContext.RemoveRange(currentDeltas);
                await dbContext.SaveChangesAsync(GetCancellationToken(cancellationToken));
            }

            option.SetIngredientDeltas(ingredientDeltas);
            foreach (var delta in option.IngredientDeltas)
            {
                dbContext.Entry(delta).State = EntityState.Added;
            }

            if (option.IngredientDeltas.Count > 0)
            {
                await dbContext.SaveChangesAsync(GetCancellationToken(cancellationToken));
            }
        }
    }
}
