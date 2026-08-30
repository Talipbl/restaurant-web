using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Options;
using Restaurant.Shared.Security;
using Volo.Abp;
using Volo.Abp.Account;
using Volo.Abp.DependencyInjection;
using Volo.Abp.Identity;
using Volo.Abp.Users;

namespace Restaurant.Web.Security;

/// <summary>
/// ABP'nin kendi <see cref="ProfileAppService"/>'ini değiştirir.
/// Yalnızca başarılı bir parola değişikliğinin ardından denetim kaydı yazmak için kullanılır.
/// </summary>
[RemoteService(IsEnabled = false)] // Bu servis yalnızca denetim kaydı için kullanılır, istemciye sunulmaz.
[Dependency(ReplaceServices = true)]
[ExposeServices(typeof(IProfileAppService), typeof(ProfileAppService), typeof(AuditedProfileAppService))]
public class AuditedProfileAppService : ProfileAppService
{
    private readonly UserPasswordManager _userPasswordManager;
    private readonly IHttpContextAccessor _httpContextAccessor;

    public AuditedProfileAppService(
        IdentityUserManager userManager,
        IOptions<IdentityOptions> identityOptions,
        UserPasswordManager userPasswordManager,
        IHttpContextAccessor httpContextAccessor)
        : base(userManager, identityOptions)
    {
        _userPasswordManager = userPasswordManager;
        _httpContextAccessor = httpContextAccessor;
    }

    // Parola değişikliğini yapan kullanıcının IP adresini almak için bir yardımcı özellik.
    private string? CurrentIpAddress => _httpContextAccessor.HttpContext?.Connection.RemoteIpAddress?.ToString();

    public override async Task ChangePasswordAsync(ChangePasswordInput input)
    {
        await base.ChangePasswordAsync(input);

        // Parola değişikliğini başarılı ise denetim kaydı yazılır.
        await _userPasswordManager.LogPasswordChangedBySelfAsync(CurrentUser.GetId(), CurrentIpAddress);
    }
}
