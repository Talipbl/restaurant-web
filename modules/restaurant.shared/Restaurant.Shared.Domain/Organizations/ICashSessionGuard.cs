using System;
using System.Threading.Tasks;

namespace Restaurant.Shared.Organizations
{
    /// <summary>
    /// bkz. REST-216/217 - Order modülünün nakit ödeme alırken sorduğu okuma-amaçlı sözleşme
    /// (IBusinessDayGuard/IBranchOperationGuard ile AYNI desen). Kasa oturumu açma/kapama/hareket
    /// ekleme burada YOKTUR; yalnızca CashSessionAppService üzerinden yapılır.
    /// </summary>
    public interface ICashSessionGuard
    {
        /// <summary>Verilen kasiyerin o an açık oturumunun Id'si, yoksa null.</summary>
        Task<Guid?> GetOpenSessionIdAsync(Guid cashierUserId);

        /// <summary>Kasiyerin açık bir kasa oturumu yoksa <see cref="Volo.Abp.BusinessException"/> fırlatır.</summary>
        Task EnsureCashSessionOpenAsync(Guid cashierUserId);
    }
}
