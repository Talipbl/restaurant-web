using System;
using System.Threading.Tasks;

namespace Restaurant.Shared.Organizations
{
    /// <summary>
    /// Stok etkili işlem yapmadan önce Order/Inventory tarafından sorulan, yalnızca OKUMA amaçlı
    /// sözleşme. Dondurma/çözme bu arayüzde bilinçli olarak YOKTUR - yazma yalnızca sayım akışı
    /// üzerinden <see cref="BranchOperationStateManager"/> ile yapılır, böylece tüketici modüller
    /// şube dondurmayı kendi başlarına tetikleyemez.
    /// </summary>
    public interface IBranchOperationGuard
    {
        /// <summary>
        /// Belirtilen şubenin stok işlemlerinin dondurulup dondurulmadığını kontrol eder.
        /// </summary>
        /// <param name="organizationUnitId">Şube kimliği.</param>
        /// <returns>Stok işlemleri donmuşsa <c>true</c>, aksi takdirde <c>false</c>.</returns>
        Task<bool> IsStockFrozenAsync(Guid organizationUnitId);

        /// <summary>
        /// Şube donmuşsa <see cref="Volo.Abp.BusinessException"/> fırlatır.
        /// </summary>
        /// <param name="organizationUnitId">Şube kimliği.</param>
        /// <exception cref="Volo.Abp.BusinessException">Şube donmuşsa fırlatılır.</exception>
        Task EnsureStockOperationsAllowedAsync(Guid organizationUnitId);
    }
}
