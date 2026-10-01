using System.Text.Json;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Options;
using Restaurant.Shared;
using Restaurant.Shared.Localization;
using Restaurant.Sync.Runtime;
using Volo.Abp.DependencyInjection;
using Volo.Abp.Domain.Repositories;
using Volo.Abp.Identity;
using Volo.Abp.Users;

namespace Restaurant.BranchBox.Middlewares;

/// <summary>
/// Kullanıcının geçerli bir kimliği olup olmadığını ve kutunun çevrimdışı oturum süresini aşmadığını denetler.
/// </summary>
public class BranchBoxSessionPolicyMiddleware : IMiddleware, ITransientDependency
{
    private const string ApiPathPrefix = "/api";
    private const string BootstrapPath = "/api/abp/application-configuration";
    private const string AccountPathPrefix = "/api/branchbox/account";

    private readonly ICurrentUser _currentUser;
    private readonly IRepository<IdentityUser, Guid> _userRepository;
    private readonly IIdentityFreshnessProvider _identityFreshnessProvider;
    private readonly BranchBoxOptions _options;
    private readonly IStringLocalizer<SharedResource> _localizer;

    public BranchBoxSessionPolicyMiddleware(
        ICurrentUser currentUser,
        IRepository<IdentityUser, Guid> userRepository,
        IIdentityFreshnessProvider identityFreshnessProvider,
        IOptions<BranchBoxOptions> options,
        IStringLocalizer<SharedResource> localizer)
    {
        _currentUser = currentUser;
        _userRepository = userRepository;
        _identityFreshnessProvider = identityFreshnessProvider;
        _options = options.Value;
        _localizer = localizer;
    }

    public async Task InvokeAsync(HttpContext context, RequestDelegate next)
    {
        if (!_currentUser.IsAuthenticated
            || !context.Request.Path.StartsWithSegments(ApiPathPrefix, StringComparison.OrdinalIgnoreCase)
            || context.Request.Path.StartsWithSegments(BootstrapPath, StringComparison.OrdinalIgnoreCase)
            || context.Request.Path.StartsWithSegments(AccountPathPrefix, StringComparison.OrdinalIgnoreCase))
        {
            await next(context);
            return;
        }

        var user = await _userRepository.FindAsync(_currentUser.GetId());

        // Kullanıcı satırı silinmişse de aynı sonuç: elimizde geçerli bir kimlik yok.
        if (user == null || !user.IsActive)
        {
            await WriteErrorAsync(
                context,
                SharedErrorCodes.BranchBoxSessionUserRevoked,
                _localizer[SharedErrorCodes.BranchBoxSessionUserRevoked]);
            return;
        }

        if (await IsOfflineTooLongAsync())
        {
            // Yer tutucu ADLIDIR ({OfflineDays}); aynı kaynak metni BusinessException yolunda da
            // kullanılıyor ve ABP orada onu exception.Data'dan dolduruyor. Burada
            // _localizer[kod, arg] çağırmak string.Format'a düşer ve adlı yer tutucuyu
            // ayrıştıramayıp FormatException verir — bir kez öyle patladı.
            var days = (int)Math.Floor(_options.OfflineSessionLifetime.TotalDays);

            await WriteErrorAsync(
                context,
                SharedErrorCodes.BranchBoxSessionOfflineExpired,
                _localizer[SharedErrorCodes.BranchBoxSessionOfflineExpired].Value
                    .Replace("{OfflineDays}", days.ToString(), StringComparison.Ordinal));
            return;
        }

        await next(context);
    }

    /// <summary>
    /// Hiç senkron olmamış kutu da "çok uzun süredir çevrimdışı" sayılır: elinde hiç kullanıcı
    /// listesi yoktur, dolayısıyla listenin tazeliği hakkında verilebilecek en kötü cevabı verir.
    /// </summary>
    private async Task<bool> IsOfflineTooLongAsync()
    {
        var freshness = await _identityFreshnessProvider.GetAsync();

        if (!freshness.HasEverSynced || freshness.Age == null)
        {
            return true;
        }

        return freshness.Age.Value > _options.OfflineSessionLifetime;
    }

    /// <summary>
    /// ABP'nin uzak servis hata zarfıyla aynı şekli yazar; React istemcinin mevcut hata işleme
    /// yolu bunu zaten anlıyor. Ham bir metin dönmek, kullanıcıya gösterilecek mesajı istemcide
    /// yeniden üretmeyi gerektirirdi.
    /// </summary>
    private static async Task WriteErrorAsync(HttpContext context, string code, string message)
    {
        context.Response.StatusCode = StatusCodes.Status401Unauthorized;
        context.Response.ContentType = "application/json";

        await context.Response.WriteAsync(JsonSerializer.Serialize(new
        {
            error = new { code, message }
        }));
    }
}
