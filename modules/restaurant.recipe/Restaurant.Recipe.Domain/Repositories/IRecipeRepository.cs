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
            Guid? productVariantId = null,
            bool? isActive = null,
            Guid? organizationUnitId = null,
            string? filter = null,
            int skipCount = 0,
            int maxResultCount = int.MaxValue,
            CancellationToken cancellationToken = default);

        Task<long> GetCountAsync(
            Guid? productVariantId = null,
            bool? isActive = null,
            Guid? organizationUnitId = null,
            string? filter = null,
            CancellationToken cancellationToken = default);

        /// <summary>
        /// Verilen IngredientDefinition'ı (RecipeItem.IngredientDefinitionId üzerinden) kullanan reçeteleri
        /// getirir - malzeme silinmeden önce referans bütünlüğü kontrolü için (bkz. REST-77).
        /// </summary>
        Task<List<Recipe>> GetListByIngredientDefinitionIdAsync(
            Guid ingredientDefinitionId,
            bool? isActive = null,
            Guid? organizationUnitId = null,
            CancellationToken cancellationToken = default);

        /// <summary>
        /// Verilen reçeteyi alt reçete olarak kullanan reçeteleri getirir - bir reçete silinmeden
        /// önce referans bütünlüğü kontrolü için (bkz. REST-174, GoodsReceiptLine ile aynı gerekçe).
        /// </summary>
        Task<List<Recipe>> GetListBySubRecipeIdAsync(
            Guid subRecipeId,
            CancellationToken cancellationToken = default);
    }
}
