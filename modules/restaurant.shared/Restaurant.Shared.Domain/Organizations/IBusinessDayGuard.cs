using System;
using System.Threading.Tasks;

namespace Restaurant.Shared.Organizations
{
    /// <summary>
    /// bkz. REST-215 - satış/stok etkili işlem yapmadan önce Order/Inventory tarafından sorulan
    /// okuma-amaçlı sözleşme (IBranchOperationGuard ile AYNI desen - bkz. o sınıfın dokümanı).
    /// Gün açma/kapama burada YOKTUR; yalnızca BusinessDayAppService üzerinden yapılır.
    /// </summary>
    public interface IBusinessDayGuard
    {
        Task<bool> IsDayOpenAsync(Guid organizationUnitId);

        /// <summary>Şubenin iş günü açık değilse <see cref="Volo.Abp.BusinessException"/> fırlatır.</summary>
        Task EnsureDayOpenAsync(Guid organizationUnitId);
    }
}
