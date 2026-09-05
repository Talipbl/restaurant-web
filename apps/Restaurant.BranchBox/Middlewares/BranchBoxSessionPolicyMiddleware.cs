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
/// bkz. REST-297 - çevrimdışı oturum ömrü ve iptal edilmiş kullanıcı.
///
/// <para>
/// İki soruyu her istekte sorar ve ikisi de yalnızca KUTUDA anlamlıdır:
/// </para>
///
/// <list type="number">
/// <item>
/// <b>Bu kullanıcı hâlâ geçerli mi?</b> İptal, kimlik senkronuyla kullanıcıyı pasifleştirerek
/// iniyor; ama pasifleşme AÇIK oturumu kendiliğinden düşürmez. ASP.NET'in güvenlik damgası
/// doğrulaması varsayılan olarak 30 dakikada bir çalışır ve zaten damga değişmediği için
/// pasifleşmeyi görmez. Bu yüzden kontrol burada, her istekte yapılıyor: aksi hâlde iptal
/// edilen kasiyer vardiyayı sonuna kadar sürdürürdü.
/// </item>
/// <item>
/// <b>Kullanıcı listesi ne kadar eski?</b> Kutu buluta
/// <see cref="BranchBoxOptions.OfflineSessionLifetime"/> süresinden uzun süre ulaşamadıysa, o
/// listeye güvenilmez: iptal haberinin gelmemiş olma ihtimali kabul edilemez hâle gelir.
/// </item>
/// </list>
///
/// <para>
/// <b>Giriş/çıkış ucu ve auth bootstrap dışarıda.</b> Kullanıcının hatayı okuyup oturumunu
/// kapatabilmesi gerekir; bootstrap ucu kapatılırsa istemci hiçbir şey render edemez ve mesaj
/// da gösterilemez (FED-160'ta yaşanan sonsuz döngü). Yeni giriş ayrıca engellenir —
/// o kontrol <c>BranchBoxSignInManager</c>'da, çünkü giriş ucu buradan muaf.
/// </para>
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
