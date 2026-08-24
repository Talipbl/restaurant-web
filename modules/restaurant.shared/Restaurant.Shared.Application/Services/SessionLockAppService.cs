using System.Threading.Tasks;
using Microsoft.AspNetCore.Http;
using Restaurant.Shared.Dtos;
using Volo.Abp.Users;

namespace Restaurant.Shared.Security
{
    /// <summary>bkz. REST-231 - ISessionLockAppService implementasyonu, her zaman CurrentUser üzerinde çalışır.</summary>
    public class SessionLockAppService : AppService, ISessionLockAppService
    {
        private readonly UserSessionLockManager _sessionLockManager;
        private readonly IHttpContextAccessor _httpContextAccessor;

        public SessionLockAppService(UserSessionLockManager sessionLockManager, IHttpContextAccessor httpContextAccessor)
        {
            _sessionLockManager = sessionLockManager;
            _httpContextAccessor = httpContextAccessor;
        }

        /// <summary>bkz. REST-234 - denetim kaydına "hangi terminal" için; proje cihaz kaydı tutmadığından yaklaşık gösterge.</summary>
        private string? CurrentIpAddress => _httpContextAccessor.HttpContext?.Connection.RemoteIpAddress?.ToString();

        public async Task LockAsync()
        {
            await _sessionLockManager.LockAsync(CurrentUser.GetId(), CurrentIpAddress);
        }

        public async Task UnlockAsync(VerifyPinDto input)
        {
            await _sessionLockManager.UnlockWithPinAsync(CurrentUser.GetId(), input.Pin, CurrentIpAddress);
        }
    }
}
