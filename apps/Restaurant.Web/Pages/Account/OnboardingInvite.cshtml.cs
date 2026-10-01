using System;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.Extensions.Logging;
using Restaurant.Shared.Enums;
using Restaurant.Shared.Onboarding;
using Volo.Abp.AspNetCore.Mvc.UI.RazorPages;
using Volo.Abp.Identity;
using Volo.Abp.MultiTenancy;
using IdentityUser = Volo.Abp.Identity.IdentityUser;

namespace Restaurant.Web.Pages.Account;

/// <summary>
/// bkz. REST-269 - davet linkinin tüketildiği yer: <c>/onboarding/{token}</c>.
///
/// Kiracı, isteğin HOSTNAME'inden çözülür (REST-235). Bu sayfa <c>?__tenant=</c> ile
/// çağrılamaz/çalışmaz - öyle olsaydı geçerli bir token, işaret edilen HERHANGİ bir kiracıda
/// oturum açmaya yarardı; REST-245'teki sızıntının aynısı.
///
/// Başarısızlıkların HEPSİ (geçersiz / süresi dolmuş / kullanılmış token, kiracı bağlamı yok,
/// admin kullanıcısı yok) kullanıcıya AYNI mesajı gösterir: farklı mesajlar, dışarıdan bir
/// kiracıda bekleyen davet olup olmadığını anlamaya yarardı.
/// </summary>
[AllowAnonymous]
public class OnboardingInviteModel : AbpPageModel
{
    private readonly OnboardingTokenManager _onboardingTokenManager;
    private readonly IIdentityUserRepository _identityUserRepository;
    private readonly SignInManager<IdentityUser> _signInManager;
    private readonly ICurrentTenant _currentTenant;
    private readonly ILogger<OnboardingInviteModel> _logger;

    public OnboardingInviteModel(
        OnboardingTokenManager onboardingTokenManager,
        IIdentityUserRepository identityUserRepository,
        SignInManager<IdentityUser> signInManager,
        ICurrentTenant currentTenant,
        ILogger<OnboardingInviteModel> logger)
    {
        _onboardingTokenManager = onboardingTokenManager;
        _identityUserRepository = identityUserRepository;
        _signInManager = signInManager;
        _currentTenant = currentTenant;
        _logger = logger;
    }

    public async Task<IActionResult> OnGetAsync(string token)
    {
        if (_currentTenant.Id == null)
        {
            LogFailure("no-tenant-context", null);
            return Page();
        }

        var tenantId = _currentTenant.Id.Value;

        var result = await _onboardingTokenManager.ValidateAsync(token);
        if (result != OnboardingInviteValidationResult.Valid)
        {
            // Gerçek neden yalnızca LOGA yazılır; ekranda tek tip mesaj gösterilir.
            LogFailure(result.ToString(), tenantId);
            return Page();
        }

        var admin = await FindAdminAsync(tenantId);
        if (admin == null)
        {
            LogFailure("admin-user-not-found", tenantId);
            return Page();
        }

        // Tek kullanım BURADA harcanır: oturum açmadan önce, böylece aynı link ikinci kez
        // çalışmaz. Status da InProgress'e geçer.
        await _onboardingTokenManager.ConsumeAsync();

        // Oturum KISITLIDIR: OnboardingDynamicClaimsContributor, Status Completed olana kadar
        // her istekte onboarding_pending claim'ini ekler ve
        // OnboardingEnforcementMiddleware wizard dışına çıkışı engeller.
        await _signInManager.SignInAsync(admin, isPersistent: false);

        _logger.LogInformation(
            "Kiracı {TenantId} için davet linki kullanıldı; ilk kurulum oturumu açıldı.",
            tenantId);

        return LocalRedirect(OnboardingEnforcementPolicy.OnboardingPath);
    }

    private async Task<IdentityUser?> FindAdminAsync(Guid tenantId)
    {
        using (_currentTenant.Change(tenantId))
        {
            return await _identityUserRepository.FindByNormalizedUserNameAsync("ADMIN");
        }
    }

    /// <summary>
    /// Başarısız denemeler denetim izine yazılır. Token ASLA loglanmaz - loglara yazmak,
    /// hash'leyerek saklama kararını tamamen boşa çıkarırdı.
    /// </summary>
    private void LogFailure(string reason, Guid? tenantId)
    {
        _logger.LogWarning(
            "Geçersiz onboarding davet denemesi. Kiracı: {TenantId}, Neden: {Reason}, IP: {IpAddress}",
            tenantId,
            reason,
            HttpContext.Connection.RemoteIpAddress?.ToString());
    }
}
