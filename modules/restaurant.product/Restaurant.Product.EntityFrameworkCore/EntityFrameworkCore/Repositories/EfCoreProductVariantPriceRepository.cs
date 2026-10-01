using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Restaurant.Products.Entities;
using Restaurant.Products.Repositories;
using Restaurant.Shared.Enums;
using Restaurant.Shared.Organizations;
using Volo.Abp.Domain.Repositories.EntityFrameworkCore;
using Volo.Abp.EntityFrameworkCore;

namespace Restaurant.Products.EntityFrameworkCore.Repositories
{
    public class EfCoreProductVariantPriceRepository : EfCoreRepository<ProductDbContext, ProductVariantPrice, Guid>, IProductVariantPriceRepository
    {
        public EfCoreProductVariantPriceRepository(IDbContextProvider<ProductDbContext> dbContextProvider)
            : base(dbContextProvider)
        {
        }

        public async Task<ProductVariantPrice?> FindEffectiveAsync(
            Guid productVariantId,
            Guid organizationUnitId,
            SalesChannel? salesChannel,
            CancellationToken cancellationToken = default)
        {
            using (DataFilter.Disable<IMultiOrganizationUnit>())
            {
                var query = await GetQueryableAsync();

                // 1) tam eşleşme: varyant + şube + kanal
                if (salesChannel.HasValue)
                {
                    var exact = await query
                        .FirstOrDefaultAsync(
                            p => p.ProductVariantId == productVariantId
                                && p.OrganizationUnitId == organizationUnitId
                                && p.SalesChannel == salesChannel.Value,
                            GetCancellationToken(cancellationToken));

                    if (exact != null)
                    {
                        return exact;
                    }
                }

                // 2) varyant + şube (kanaldan bağımsız varsayılan)
                return await query
                    .FirstOrDefaultAsync(
                        p => p.ProductVariantId == productVariantId
                            && p.OrganizationUnitId == organizationUnitId
                            && p.SalesChannel == null,
                        GetCancellationToken(cancellationToken));
            }
        }

        public async Task<List<ProductVariantPrice>> GetListByProductVariantIdAsync(
            Guid productVariantId,
            CancellationToken cancellationToken = default)
        {
            using (DataFilter.Disable<IMultiOrganizationUnit>())
            {
                var query = await GetQueryableAsync();

                return await query
                    .Where(p => p.ProductVariantId == productVariantId)
                    .ToListAsync(GetCancellationToken(cancellationToken));
            }
        }
    }
}
