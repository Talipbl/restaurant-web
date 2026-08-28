using System;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Restaurant.Shared.Dtos;
using Restaurant.Shared.Permissions;
using Restaurant.Shared.Security;
using Volo.Abp;
using Volo.Abp.Authorization;
using Volo.Abp.Identity;
using Volo.Abp.Users;

namespace Restaurant.Shared.Security
{
    /// <summary>IUserPasswordAdminAppService implementasyonu - yetki ve şube kapsamı burada, parola yazımı UserPasswordManager'da.</summary>
    public class UserPasswordAdminAppService : AppService, IUserPasswordAdminAppService
    {
        private readonly UserPasswordManager _userPasswordManager;
        private readonly IIdentityUserRepository _userRepository;
        private readonly IHttpContextAccessor _httpContextAccessor;

        public UserPasswordAdminAppService(
            UserPasswordManager userPasswordManager,
            IIdentityUserRepository userRepository,
            IHttpContextAccessor httpContextAccessor)
        {
            _userPasswordManager = userPasswordManager;
            _userRepository = userRepository;
            _httpContextAccessor = httpContextAccessor;
        }

        /// <summary>SessionLockAppService.CurrentIpAddress İLE AYNI gerekçe (REST-234).</summary>
        private string? CurrentIpAddress => _httpContextAccessor.HttpContext?.Connection.RemoteIpAddress?.ToString();

        [Authorize(Policy = SharedPermissions.Users.ResetPassword)]
        public async Task ResetPasswordAsync(Guid userId, ResetUserPasswordDto input)
        {
            // Kiracı sınırı için ayrı bir kontrol YOK - ABP'nin çok kiracılı veri filtresi zaten
            // başka kiracının (veya host'un) kullanıcısını görünmez kılar ve GetByIdAsync
            // EntityNotFoundException fırlatır. Hazır korumayı yeniden yazmıyoruz.
            await EnsureUserInScopeAsync(userId);

            await _userPasswordManager.ResetPasswordAsync(
                userId,
                input.NewPassword,
                CurrentUser.GetId(),
                CurrentIpAddress);
        }

        /// <summary>
        /// Şube (OU) kapsamı: OrganizationUnits.ViewAll izni olan (kiracı yöneticisi) herkese
        /// dokunabilir; olmayan (ör. şube müdürü) yalnızca KENDİSİYLE ortak bir şubede olan
        /// kullanıcıya dokunabilir. Bu ayrım, projenin OrganizationUnits.ViewAll deseninin aynısıdır.
        /// </summary>
        private async Task EnsureUserInScopeAsync(Guid targetUserId)
        {
            if (await AuthorizationService.IsGrantedAsync(SharedPermissions.OrganizationUnits.ViewAll))
            {
                return;
            }

            var actorOrganizationUnitIds = (await _userRepository.GetOrganizationUnitsAsync(CurrentUser.GetId()))
                .Select(ou => ou.Id)
                .ToHashSet();

            var targetOrganizationUnitIds = (await _userRepository.GetOrganizationUnitsAsync(targetUserId))
                .Select(ou => ou.Id);

            if (!targetOrganizationUnitIds.Any(actorOrganizationUnitIds.Contains))
            {
                throw new BusinessException(SharedErrorCodes.UserPasswordUserOutOfScope)
                    .WithData("UserId", targetUserId);
            }
        }
    }
}
