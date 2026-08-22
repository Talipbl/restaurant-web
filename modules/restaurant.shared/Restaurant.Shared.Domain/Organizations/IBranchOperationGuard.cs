using System;
using System.Threading.Tasks;

namespace Restaurant.Shared.Organizations
{
    /// <summary>
    /// bkz. REST-207 - stok etkili işlem yapmadan önce Order/Inventory tarafından sorulan
    /// okuma-amaçlı sözleşme. Yazma (dondurma/çözme) bu arayüzde YOKTUR; yalnızca sayım akışı
    /// (bkz. <see cref="BranchOperationStateManager"/>) tarafından yapılır.
    /// </summary>
    public interface IBranchOperationGuard
    {
        Task<bool> IsStockFrozenAsync(Guid organizationUnitId);

        /// <summary>Şube donmuşsa <see cref="Volo.Abp.BusinessException"/> fırlatır.</summary>
        Task EnsureStockOperationsAllowedAsync(Guid organizationUnitId);
    }
}
