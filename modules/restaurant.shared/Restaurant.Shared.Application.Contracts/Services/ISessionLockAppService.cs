using System.Threading.Tasks;
using Restaurant.Shared.Dtos;
using Volo.Abp.Application.Services;

namespace Restaurant.Shared.Security
{
    /// <summary>
    /// bkz. REST-231 - oturum kilitleme/PIN ile açma. Her zaman ÇAĞIRANIN kendi kullanıcısı
    /// üzerinde çalışır. Gerçek enforcement (kilitliyken diğer tüm isteklerin reddi) burada DEĞİL,
    /// sunucu tarafında bir middleware'de yapılır (bkz. RequirePinSetupMiddleware İLE AYNI desen,
    /// SessionLockEnforcementMiddleware) - tek tek endpoint'lere if dağıtılmaz.
    /// </summary>
    public interface ISessionLockAppService : IApplicationService
    {
        Task LockAsync();

        /// <summary>Doğru PIN kilidi açar. Yanlış PIN veya deneme sınırı aşımı BusinessException fırlatır.</summary>
        Task UnlockAsync(VerifyPinDto input);
    }
}
