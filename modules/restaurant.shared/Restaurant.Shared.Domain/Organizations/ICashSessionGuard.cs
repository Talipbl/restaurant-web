using System;
using System.Threading.Tasks;

namespace Restaurant.Shared.Organizations
{
    /// <summary>
    /// Kasiyerin o an açık bir kasa oturumu olup olmadığını kontrol etmek için kullanılan servis arayüzü.
    /// </summary>
    public interface ICashSessionGuard
    {
        /// <summary>Verilen kasiyerin o an açık oturumunun Id'si, yoksa null.</summary>
        Task<Guid?> GetOpenSessionIdAsync(Guid cashierUserId);

        /// <summary>Kasiyerin açık bir kasa oturumu yoksa <see cref="Volo.Abp.BusinessException"/> fırlatır.</summary>
        /// <exception cref="Volo.Abp.BusinessException">Kasiyerin açık bir oturumu yoksa fırlatılır.</exception>
        Task EnsureCashSessionOpenAsync(Guid cashierUserId);
    }
}
