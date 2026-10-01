using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Restaurant.Products.Entities;
using Volo.Abp.Domain.Repositories;

namespace Restaurant.Products.Repositories
{
    public interface IProductCostSnapshotRepository : IRepository<ProductCostSnapshot, Guid>
    {
        /// <summary>
        /// bkz. REST-201 - bir ürünün maliyet geçmişi: verilen şubede, verilen ürün için
        /// (opsiyonel tarih aralığında) oluşmuş tüm anlık görüntüler, tarihe göre ARTAN sıralı.
        /// </summary>
        Task<List<ProductCostSnapshot>> GetListAsync(
            Guid organizationUnitId,
            Guid productVariantId,
            DateTime? fromDate = null,
            DateTime? toDate = null,
            CancellationToken cancellationToken = default);
    }
}
