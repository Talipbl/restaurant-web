using Microsoft.EntityFrameworkCore;
using Restaurant.Products.Entities;
using Restaurant.Products.Repositories;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Volo.Abp.Domain.Repositories.EntityFrameworkCore;
using Volo.Abp.EntityFrameworkCore;

namespace Restaurant.Products.EntityFrameworkCore.Repositories
{
    public class EfCoreProductBarcodeRepository : EfCoreRepository<ProductDbContext, ProductBarcode, Guid>, IProductBarcodeRepository
    {
        public EfCoreProductBarcodeRepository(IDbContextProvider<ProductDbContext> dbContextProvider)
            : base(dbContextProvider)
        {
        }

        public async Task<List<ProductBarcode>> GetListByProductVariantIdAsync(Guid productVariantId, CancellationToken cancellationToken = default)
        {
            var query = await GetQueryableAsync();

            return await query
                .Where(b => b.ProductVariantId == productVariantId)
                .OrderByDescending(b => b.IsPrimary).ThenBy(b => b.Value)
                .ToListAsync(GetCancellationToken(cancellationToken));
        }

        public async Task<ProductBarcode?> FindActiveByNormalizedValueAsync(string normalizedValue, CancellationToken cancellationToken = default)
        {
            var query = await GetQueryableAsync();

            return await query
                .Where(b => b.IsActive && b.NormalizedValue == normalizedValue)
                .FirstOrDefaultAsync(GetCancellationToken(cancellationToken));
        }

        public async Task<bool> AnyActiveWithNormalizedValueAsync(string normalizedValue, Guid? excludedId = null, CancellationToken cancellationToken = default)
        {
            var query = await GetQueryableAsync();

            return await query
                .Where(b => b.IsActive && b.NormalizedValue == normalizedValue)
                .Where(b => excludedId == null || b.Id != excludedId.Value)
                .AnyAsync(GetCancellationToken(cancellationToken));
        }
    }
}
