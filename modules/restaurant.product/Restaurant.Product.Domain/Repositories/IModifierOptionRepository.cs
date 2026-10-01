using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Restaurant.Products.Entities;
using Volo.Abp.Domain.Repositories;

namespace Restaurant.Products.Repositories
{
    public interface IModifierOptionRepository : IRepository<ModifierOption, Guid>
    {
        /// <summary>
        /// Replaces an option's owned ingredient deltas while preserving EF Core's entity states.
        /// </summary>
        Task ReplaceIngredientDeltasAsync(
            ModifierOption option,
            IEnumerable<ModifierIngredientDelta> ingredientDeltas,
            CancellationToken cancellationToken = default);
    }
}
