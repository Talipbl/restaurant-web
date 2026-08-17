using Restaurant.Products.Entities;
using Restaurant.Shared.Enums;
using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Volo.Abp.Domain.Repositories;

namespace Restaurant.Products.Repositories
{
    public interface IProductVariantPriceRepository : IRepository<ProductVariantPrice, Guid>
    {
        /// <summary>
        /// bkz. REST-180 - varyant+şube+kanal → varyant+şube (SalesChannel=null) zincirini iki
        /// adımda arar; ikisi de yoksa null döner (çağıran taraf ProductVariant.Price'a düşer).
        /// organizationUnitId açıkça verildiğinden ambient/current-OU filtresi devre dışı bırakılır
        /// (bkz. ProductOrganizationUnit repository'sindeki AYNI desen).
        /// </summary>
        Task<ProductVariantPrice?> FindEffectiveAsync(
            Guid productVariantId,
            Guid organizationUnitId,
            SalesChannel? salesChannel,
            CancellationToken cancellationToken = default);

        Task<List<ProductVariantPrice>> GetListByProductVariantIdAsync(
            Guid productVariantId,
            CancellationToken cancellationToken = default);
    }
}
