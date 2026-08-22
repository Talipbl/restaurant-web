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
        /// <summary>
        /// Ingredient (stok) kayıtlarını tenant geneli IngredientDefinition (tanım) ile join ederek
        /// filtreler/sıralar - isim/kod filtresi ve sıralaması tanım üzerinden yapılabilsin diye.
        /// </summary>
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
        /// Verilen ID listesindeki ingredient'leri (stok kayıtları) tanımlarıyla birlikte getirir
        /// (bkz. REST-165 - kısmi sayım kapsamı seçimi).
        /// </summary>
        Task<List<IngredientWithDefinition>> GetListWithDefinitionByIdsAsync(IEnumerable<Guid> ingredientIds, CancellationToken cancellationToken = default);

        /// <summary>
        /// Verilen ingredient (stok) ID'lerinin tanım adlarını getirir (toplu yetersiz stok mesajı için).
        /// </summary>
        Task<List<string>> GetDefinitionNamesAsync(IEnumerable<Guid> ingredientIds, CancellationToken cancellationToken = default);
    }
}
