using System.Threading.Tasks;
using Microsoft.AspNetCore.Http;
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
/// ABP'nin kendi <see cref="ProfileAppService"/>'ini DEĞİŞTİRİR (replace), sarmalamaz - amaç
/// yalnızca başarılı bir parola değişikliğinin ardından denetim kaydı yazmaktır. Parola
/// doğrulaması, dış sağlayıcı kontrolü ve parola politikası BİLİNÇLİ olarak base'de kalır;
/// yeniden yazılmaz.
///
/// Neden Shared modülünde DEĞİL: shared modülünün Account modülüne bağımlılığı yok ve olmamalı.
/// Web (kompozisyon kökü) hem Account.Application'a hem de Shared.Domain'e zaten bağımlı - bu
/// birleştirmenin doğal yeri burası.
/// </summary>
// ConfigureAutoApiControllers Restaurant.Web assembly'sindeki TÜM app service'leri otomatik
// controller'a çevirir - bu sınıf muaf tutulmazsa ABP onu ayrıca /api/app/audited-profile
// altında İKİNCİ bir uç olarak yayımlar (swagger'da doğrulandı). Bu sınıf bir uç DEĞİL, mevcut
// /api/account/my-profile ucunun arkasındaki implementasyondur.
[RemoteService(IsEnabled = false)]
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

    /// <summary>SessionLockAppService.CurrentIpAddress İLE AYNI gerekçe (REST-234).</summary>
    private string? CurrentIpAddress => _httpContextAccessor.HttpContext?.Connection.RemoteIpAddress?.ToString();

    public override async Task ChangePasswordAsync(ChangePasswordInput input)
    {
        // Denetim kaydı base BAŞARIYLA döndükten SONRA yazılır - yanlış mevcut parola gibi
        // başarısız denemeler "parola değişti" olarak kayda geçmemeli.
        await base.ChangePasswordAsync(input);

        await _userPasswordManager.LogPasswordChangedBySelfAsync(CurrentUser.GetId(), CurrentIpAddress);
    }
}
