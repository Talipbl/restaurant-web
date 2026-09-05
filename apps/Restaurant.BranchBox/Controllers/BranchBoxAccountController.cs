using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Restaurant.BranchBox.Security;
using Volo.Abp.AspNetCore.Mvc;
using Volo.Abp.Auditing;

namespace Restaurant.BranchBox.Controllers;

/// <summary>
/// bkz. REST-297 - kutunun kendi giriş uç noktası.
///
/// <para>
/// Bulut host'undaki <c>/Account/Login</c> Razor akışının kutudaki karşılığı DEĞİL: kutuda
/// Account modülü ve tema bilerek yok, arayüz <c>/app</c> altındaki React. Bu yüzden uç nokta
/// JSON döner ve yönlendirme yapmaz.
/// </para>
///
/// <para>
/// Uç nokta <c>ApiAllowListMiddleware</c>'in listesinde olmak zorunda; listede olmayan yol
/// kutuda 404'tür. Yani bu controller'ı yazmak tek başına onu erişilebilir yapmaz.
/// </para>
/// </summary>
[Route("api/branchbox/account")]
public class BranchBoxAccountController : AbpControllerBase
{
    private readonly BranchBoxSignInManager _signInManager;

    public BranchBoxAccountController(BranchBoxSignInManager signInManager)
    {
        _signInManager = signInManager;
    }

    /// <summary>
    /// Kullanıcı adı + PIN ile giriş. Başarılıysa kutunun çerezi set edilir.
    ///
    /// Denetim kaydı KAPALI: gövde PIN taşıyor ve ABP denetim kaydı istek gövdesini saklıyor.
    /// Giriş denemelerinin ayrı bir denetim izi olacak (bkz. REST-297 → P5); o iz PIN'i değil
    /// sonucu taşır.
    /// </summary>
    [HttpPost("login")]
    [AllowAnonymous]
    [DisableAuditing]
    public async Task<BranchBoxLoginResultDto> LoginAsync([FromBody] BranchBoxLoginDto input)
    {
        var user = await _signInManager.SignInWithPinAsync(
            input.UserName,
            input.Pin,
            HttpContext.Connection.RemoteIpAddress?.ToString());

        return new BranchBoxLoginResultDto
        {
            UserId = user.Id,
            UserName = user.UserName,
            Name = user.Name,
            Surname = user.Surname
        };
    }

    /// <summary>Oturumu kapatır. Kimliği doğrulanmamış çağrı da sorunsuz tamamlanır.</summary>
    [HttpPost("logout")]
    [AllowAnonymous]
    public Task LogoutAsync()
    {
        return _signInManager.SignOutAsync();
    }
}

public class BranchBoxLoginDto
{
    [Required]
    [StringLength(256)]
    public string UserName { get; set; } = string.Empty;

    /// <summary>PIN denetim kaydına YAZILMAZ.</summary>
    [Required]
    [StringLength(32)]
    [DisableAuditing]
    public string Pin { get; set; } = string.Empty;
}

public class BranchBoxLoginResultDto
{
    public Guid UserId { get; set; }

    public string UserName { get; set; } = string.Empty;

    public string? Name { get; set; }

    public string? Surname { get; set; }
}
