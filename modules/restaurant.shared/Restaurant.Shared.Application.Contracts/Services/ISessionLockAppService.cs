using System.Threading.Tasks;
using Restaurant.Shared.Dtos;
using Volo.Abp.Application.Services;

namespace Restaurant.Shared.Security
{
    /// <summary>
    /// Kullanıcı oturum kilitleme ve açma işlemlerini yöneten uygulama servisi. Bu servis, kullanıcıların oturumlarını PIN ile kilitlemelerine ve doğru PIN ile açmalarına olanak tanır. Yanlış PIN veya deneme sınırı aşımı durumunda BusinessException fırlatır.
    /// </summary>
    public interface ISessionLockAppService : IApplicationService
    {
        Task LockAsync();

        /// <summary>Doğru PIN kilidi açar. Yanlış PIN veya deneme sınırı aşımı BusinessException fırlatır.</summary>
        Task UnlockAsync(VerifyPinDto input);
    }
}
