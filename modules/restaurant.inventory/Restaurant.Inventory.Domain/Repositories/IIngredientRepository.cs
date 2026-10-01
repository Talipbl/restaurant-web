using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Restaurant.Inventory.Entities;
using Volo.Abp.Domain.Repositories;

namespace Restaurant.Inventory.Repositories
{
    public interface IIngredientRepository : IRepository<Ingredient, Guid>
    {
        Task<List<IngredientWithDefinition>> GetListWithDefinitionAsync(
            bool? isActive = null,
            bool? isBelowReorderPoint = null,
            Guid? preferredSupplierId = null,
            string? filter = null,
            string? sorting = null,
            int skipCount = 0,
            int maxResultCount = int.MaxValue,
            CancellationToken cancellationToken = default);

        Task<long> GetCountWithDefinitionAsync(
            bool? isActive = null,
            bool? isBelowReorderPoint = null,
            Guid? preferredSupplierId = null,
            string? filter = null,
            CancellationToken cancellationToken = default);

        Task<List<IngredientWithDefinition>> GetActiveListWithDefinitionAsync(CancellationToken cancellationToken = default);

        /// <summary>
        /// Verilen ingredient (stok) ID'lerinin tanım adlarını ve diğer bilgilerini getirir.
        /// </summary>
        Task<List<IngredientWithDefinition>> GetListWithDefinitionByIdsAsync(IEnumerable<Guid> ingredientIds, CancellationToken cancellationToken = default);

        /// <summary>
        /// Verilen ingredient (stok) ID'lerinin tanım adlarını getirir.
        /// </summary>
        Task<List<string>> GetDefinitionNamesAsync(IEnumerable<Guid> ingredientIds, CancellationToken cancellationToken = default);
    }
}
