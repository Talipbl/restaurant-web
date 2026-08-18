using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Restaurant.Products.Entities;
using Volo.Abp.Domain.Repositories;

namespace Restaurant.Products.Repositories
{
    public interface IProductVariantRepository : IRepository<ProductVariant, Guid>
    {
        Task<List<ProductVariant>> GetListByProductIdAsync(Guid productId, CancellationToken cancellationToken = default);

        Task<ProductVariant?> GetDefaultAsync(Guid productId, CancellationToken cancellationToken = default);

        Task<long> CountByProductIdAsync(Guid productId, CancellationToken cancellationToken = default);

        /// <summary>
        /// bkz. ProductsAppService.GetLookupAsync / RecipeAppService, Recipes/Edit.cshtml.cs - aktif
        /// varyantları, gösterim adı için Product ile birlikte tek sorguda döner (REST-75 deseni).
        /// </summary>
        Task<List<ProductVariant>> GetActiveListWithProductAsync(CancellationToken cancellationToken = default);
    }
}
