using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Restaurant.Products.Entities;
using Volo.Abp.Domain.Repositories;

namespace Restaurant.Products.Repositories
{
    public interface IProductOrganizationUnitRepository : IRepository<ProductOrganizationUnit, Guid>
    {
        /// <summary>
        /// bkz. REST-203 - belirtilen şubede satışa açık ürün VARYANTLARINI (sahibi Product'ın
        /// filtre alanlarına - kategori/aktiflik/menü/isim - göre süzülmüş) getirir. Şube ID'si
        /// açıkça verildiğinden, ambient/current-OU'ya göre çalışan global IMultiOrganizationUnit
        /// filtresi bu metot içinde bilinçli olarak devre dışı bırakılır (bkz. ProductAvailabilityAppService).
        /// </summary>
        Task<List<ProductVariant>> GetAvailableProductsAsync(
            Guid organizationUnitId,
            List<Guid>? categoryIds = null,
            bool? isActive = null,
            bool? isAvailableInMenu = null,
            string? filter = null,
            int skipCount = 0,
            int maxResultCount = int.MaxValue,
            CancellationToken cancellationToken = default);

        Task<long> GetAvailableProductsCountAsync(
            Guid organizationUnitId,
            List<Guid>? categoryIds = null,
            bool? isActive = null,
            bool? isAvailableInMenu = null,
            string? filter = null,
            CancellationToken cancellationToken = default);
    }
}
