using Restaurant.Products.Entities;
using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Volo.Abp.Domain.Repositories;

namespace Restaurant.Products.Repositories
{
    /// <summary>bkz. REST-282 - barkod aramaları DAİMA normalize edilmiş değer üzerinden yapılır (bkz. ProductBarcode.Normalize).</summary>
    public interface IProductBarcodeRepository : IRepository<ProductBarcode, Guid>
    {
        Task<List<ProductBarcode>> GetListByProductVariantIdAsync(Guid productVariantId, CancellationToken cancellationToken = default);

        /// <summary>Satış akışının kullandığı arama - yalnızca AKTİF barkodu döner (pasif/kaldırılmış barkod satışta sonuç vermez).</summary>
        Task<ProductBarcode?> FindActiveByNormalizedValueAsync(string normalizedValue, CancellationToken cancellationToken = default);

        /// <summary>Benzersizlik kontrolü - aynı kaydın kendisi hariç tutulabilir (güncelleme senaryosu).</summary>
        Task<bool> AnyActiveWithNormalizedValueAsync(string normalizedValue, Guid? excludedId = null, CancellationToken cancellationToken = default);
    }
}
