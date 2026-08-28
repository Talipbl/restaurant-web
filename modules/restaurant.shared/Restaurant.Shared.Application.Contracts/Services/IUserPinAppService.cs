using System.Threading.Tasks;
using Restaurant.Shared.Dtos;
using Volo.Abp.Application.Services;

namespace Restaurant.Shared.Security
{
    /// <summary>
    /// bkz. REST-230 - kullanıcının kendi PIN'ini yönetmesi. Her zaman ÇAĞIRANIN kendi kullanıcısı
    /// üzerinde çalışır - başka bir kullanıcının PIN'ini görme/belirleme ucu YOKTUR (admin dahil).
    /// </summary>
    public interface IUserPinAppService : IApplicationService
    {
        Task<PinStatusDto> GetStatusAsync();

        /// <summary>PIN zaten varsa reddedilir - değiştirmek için <see cref="ChangePinAsync"/> kullanılır.</summary>
        Task SetInitialPinAsync(SetInitialPinDto input);

        /// <summary>Mevcut PIN doğrulanmadan yeni PIN kabul edilmez.</summary>
        Task ChangePinAsync(ChangePinDto input);

        /// <summary>
        /// bkz. REST-233 - "PIN'imi unuttum" akışı. Mevcut PIN İSTEMEZ - yalnızca [Authorize]
        /// yeterli (REST-230 kararı: tam giriş zaten yeterince güçlü doğrulama). Frontend bu ucu
        /// yalnızca kullanıcı tam giriş (kullanıcı adı+parola) yaptıktan SONRA çağırmalı.
        /// </summary>
        Task ResetPinAsync(SetInitialPinDto input);
    }
}
