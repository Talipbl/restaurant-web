using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Options;
using Restaurant.Shared;
using Restaurant.Shared.Entities;
using Restaurant.Shared.Security;
using Restaurant.Shared.Settings;
using Restaurant.Sync.Runtime;
using Volo.Abp;
using Volo.Abp.DependencyInjection;
using Volo.Abp.Domain.Repositories;
using Volo.Abp.Guids;
using Volo.Abp.Settings;
using Volo.Abp.Uow;
using IdentityUser = Volo.Abp.Identity.IdentityUser;

namespace Restaurant.BranchBox.Security;

/// <summary>
/// Kullanıcıyı PIN ile doğrulayan ve kutunun kendi çerezini veren servis. Başarısızlıkta istisna
/// atar; çağıran uç nokta bunu hata koduna çevirir.
/// </summary>
public class BranchBoxSignInManager : ITransientDependency
{
    private readonly IRepository<IdentityUser, Guid> _userRepository;
    private readonly UserPinManager _userPinManager;
    private readonly SignInManager<IdentityUser> _signInManager;
    private readonly ILookupNormalizer _lookupNormalizer;
    private readonly ISettingProvider _settingProvider;
    private readonly IIdentityFreshnessProvider _identityFreshnessProvider;
    private readonly BranchBoxOptions _boxOptions;
    private readonly IRepository<BranchBoxLoginAuditLog, Guid> _loginAuditRepository;
    private readonly IUnitOfWorkManager _unitOfWorkManager;
    private readonly IGuidGenerator _guidGenerator;

    public BranchBoxSignInManager(
        IRepository<IdentityUser, Guid> userRepository,
        UserPinManager userPinManager,
        SignInManager<IdentityUser> signInManager,
        ILookupNormalizer lookupNormalizer,
        ISettingProvider settingProvider,
        IIdentityFreshnessProvider identityFreshnessProvider,
        IOptions<BranchBoxOptions> boxOptions,
        IRepository<BranchBoxLoginAuditLog, Guid> loginAuditRepository,
        IUnitOfWorkManager unitOfWorkManager,
        IGuidGenerator guidGenerator)
    {
        _loginAuditRepository = loginAuditRepository;
        _unitOfWorkManager = unitOfWorkManager;
        _guidGenerator = guidGenerator;
        _userRepository = userRepository;
        _userPinManager = userPinManager;
        _signInManager = signInManager;
        _lookupNormalizer = lookupNormalizer;
        _settingProvider = settingProvider;
        _identityFreshnessProvider = identityFreshnessProvider;
        _boxOptions = boxOptions.Value;
    }

    /// <summary>
    /// Kullanıcıyı PIN ile doğrular ve kutunun kendi çerezini verir. Başarısızlıkta istisna
    /// atar; çağıran uç nokta bunu hata koduna çevirir.
    /// </summary>
    public virtual async Task<IdentityUser> SignInWithPinAsync(
        string userName,
        string pin,
        string? ipAddress = null)
    {
        Guid? attemptedUserId = null;

        try
        {
            var user = await AuthenticateAsync(userName, pin, id => attemptedUserId = id);

            await RecordAttemptAsync(attemptedUserId, userName, isSuccessful: true, failureCode: null, ipAddress);

            return user;
        }
        catch (BusinessException exception)
        {
            await RecordAttemptAsync(attemptedUserId, userName, isSuccessful: false, exception.Code, ipAddress);
            throw;
        }
    }

    private async Task<IdentityUser> AuthenticateAsync(
        string userName,
        string pin,
        Action<Guid?> reportUserId)
    {
        // Çevrimdışı ömür kontrolü EN BAŞTA: kullanıcı adı bile doğrulanmadan. Sonra yapılsaydı,
        // süresi dolmuş bir kutu yine de "bu kullanıcı var mı" sorusunu deneme yanılmayla
        // cevaplayan bir yüzey sunardı.
        await EnsureOfflineSessionAllowedAsync();

        var user = await FindUserAsync(userName);
        reportUserId(user?.Id);

        // Kullanıcı yok, pasif ya da PIN yanlış: hepsi TEK hata. Ayrıştırmak, kutuya erişebilen
        // birine "bu kullanıcı var mı" sorusunu deneme yanılmayla cevaplatırdı.
        if (user == null || !user.IsActive)
        {
            throw new BusinessException(SharedErrorCodes.BranchBoxLoginFailed);
        }

        if (!await _userPinManager.HasPinAsync(user.Id))
        {
            throw new BusinessException(SharedErrorCodes.BranchBoxLoginPinNotSet);
        }

        var maxAttempts = await _settingProvider.GetAsync<int>(SharedSettings.MaxPinUnlockAttempts);

        // Sınır kontrolü doğrulamadan ÖNCE: sonra yapılsaydı her deneme sayacı bir artırır ve
        // sınır fiilen hiç dolmazdı.
        if (await _userPinManager.GetFailedAttemptCountAsync(user.Id) >= maxAttempts)
        {
            throw new BusinessException(SharedErrorCodes.BranchBoxLoginPinAttemptsExceeded)
                .WithData("MaxAttempts", maxAttempts);
        }

        if (!await VerifyPinInOwnUnitOfWorkAsync(user.Id, pin))
        {
            var failedAfter = await _userPinManager.GetFailedAttemptCountAsync(user.Id);

            throw new BusinessException(SharedErrorCodes.BranchBoxLoginFailed)
                .WithData("RemainingAttempts", Math.Max(maxAttempts - failedAfter, 0))
                .WithData("MaxAttempts", maxAttempts);
        }

        // isPersistent: false — kalıcı çerez, çalınan bir POS tabletinde süresiz oturum demektir.
        // Çevrimdışı oturum ömrü politikası ayrıca uygulanacak (bkz. REST-297 → P4).
        await _signInManager.SignInAsync(user, isPersistent: false);

        return user;
    }

    public virtual Task SignOutAsync()
    {
        return _signInManager.SignOutAsync();
    }

    /// <summary>
    /// Kendi iş biriminde PIN doğrulaması yapar. Başarısız denemelerin izi, isteğin iş birimi geri
    /// alındığında da kalmalıdır. Aksi hâlde denetim izi yalnız başarılı girişleri gösterirdi.
    /// </summary>
    private async Task<bool> VerifyPinInOwnUnitOfWorkAsync(Guid userId, string pin)
    {
        using var uow = _unitOfWorkManager.Begin(requiresNew: true, isTransactional: false);

        var isValid = await _userPinManager.VerifyPinAsync(userId, pin);

        await uow.CompleteAsync();

        return isValid;
    }

    /// <summary>
    /// Denetim kaydını KENDİ iş biriminde yazar; başarısız denemenin izi, isteğin iş birimi geri
    /// alındığında da kalmalıdır. Aksi hâlde denetim izi yalnız BAŞARILI girişleri gösterirdi —
    /// yani tam da görülmesi gereken şeyi göstermezdi.
    /// </summary>
    private async Task RecordAttemptAsync(
        Guid? userId,
        string userName,
        bool isSuccessful,
        string? failureCode,
        string? ipAddress)
    {
        using var uow = _unitOfWorkManager.Begin(requiresNew: true, isTransactional: false);

        await _loginAuditRepository.InsertAsync(
            new BranchBoxLoginAuditLog(
                _guidGenerator.Create(),
                _boxOptions.OrganizationUnitId,
                userId,
                userName ?? string.Empty,
                isSuccessful,
                failureCode,
                ipAddress),
            autoSave: true);

        await uow.CompleteAsync();
    }

    /// <summary>
    /// Kutu izin verilen süreden uzun süredir buluta ulaşamadıysa yeni giriş kabul edilmez.
    ///
    /// Hiç senkron olmamış kutu da bu kapsamdadır: elinde kullanıcı listesi yoktur, dolayısıyla
    /// "iptal edilmiş olabilir mi" sorusuna verebileceği hiçbir güvence yoktur.
    /// </summary>
    private async Task EnsureOfflineSessionAllowedAsync()
    {
        var freshness = await _identityFreshnessProvider.GetAsync();

        var isExpired = !freshness.HasEverSynced
            || freshness.Age == null
            || freshness.Age.Value > _boxOptions.OfflineSessionLifetime;

        if (isExpired)
        {
            throw new BusinessException(SharedErrorCodes.BranchBoxSessionOfflineExpired)
                .WithData("OfflineDays", (int)Math.Floor(_boxOptions.OfflineSessionLifetime.TotalDays));
        }
    }

    /// <summary>
    /// Kullanıcıyı kullanıcı adıyla bulur. Yoksa null döner. Normalleştirilmiş kullanıcı adıyla sorgular.
    /// </summary>
    private async Task<IdentityUser?> FindUserAsync(string userName)
    {
        if (userName.IsNullOrWhiteSpace())
        {
            return null;
        }

        var normalized = _lookupNormalizer.NormalizeName(userName);
        var query = await _userRepository.GetQueryableAsync();

        return query.FirstOrDefault(u => u.NormalizedUserName == normalized);
    }
}
