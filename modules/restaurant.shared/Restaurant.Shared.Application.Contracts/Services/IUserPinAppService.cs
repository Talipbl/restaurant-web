using System.Threading.Tasks;
using Restaurant.Shared.Dtos;
using Volo.Abp.Application.Services;

namespace Restaurant.Shared.Security
{
    /// <summary>
    /// Kullanıcı PIN'i ile ilgili işlemleri tanımlar.
    /// </summary>
    public interface IUserPinAppService : IApplicationService
    {
        Task<PinStatusDto> GetStatusAsync();

        /// <summary>PIN zaten varsa reddedilir - değiştirmek için <see cref="ChangePinAsync"/> kullanılır.</summary>
        Task SetInitialPinAsync(SetInitialPinDto input);

        /// <summary>Mevcut PIN doğrulanmadan yeni PIN kabul edilmez.</summary>
        Task ChangePinAsync(ChangePinDto input);

        /// <summary>
        /// PIN'i sıfırlar ve yeni PIN belirler. Mevcut PIN doğrulaması yapılmaz.
        /// </summary>
        Task ResetPinAsync(SetInitialPinDto input);
    }
}
