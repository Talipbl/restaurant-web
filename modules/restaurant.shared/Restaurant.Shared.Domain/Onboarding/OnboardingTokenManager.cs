using System;
using System.Buffers.Text;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Threading.Tasks;
using Restaurant.Shared.Enums;
using Restaurant.Shared.Settings;
using Volo.Abp;
using Volo.Abp.Domain.Services;
using Volo.Abp.SettingManagement;

namespace Restaurant.Shared.Onboarding;

/// <summary>
/// bkz. REST-267 - davet token'ının tek üretme/doğrulama/tüketme yolu.
///
/// Ham token YALNIZCA <see cref="IssueAsync"/> dönüşünde, bir kez var olur; veritabanında
/// yalnızca SHA-256 hash'i tutulur. Bu yüzden "mevcut linki göster" diye bir şey yoktur -
/// linki yeniden göstermek, yeni token üretmek demektir (REST-268).
///
/// BİLİNEN SINIR (kabul edilmiş): ayar yazımında satır kilidi/concurrency stamp olmadığı için
/// "tek kullanımlık" garantisi atomik DEĞİL - eşzamanlı iki istek token'ı iki kez tüketebilir.
/// Pratikte ikisi de aynı admin olduğu için kabul ediliyor; kesin garanti gerekirse token küçük
/// bir entity'ye taşınır.
/// </summary>
public class OnboardingTokenManager : DomainService
{
    /// <summary>32 byte = 256 bit entropi.</summary>
    public const int TokenByteLength = 32;

    public static readonly TimeSpan DefaultLifetime = TimeSpan.FromHours(72);

    private readonly ISettingManager _settingManager;

    public OnboardingTokenManager(ISettingManager settingManager)
    {
        _settingManager = settingManager;
    }

    /// <summary>
    /// Kiracı için yeni bir davet token'ı üretir ve varsa öncekini geçersiz kılar.
    /// Dönen ham token çağırana AİTTİR ve bir daha okunamaz - loglanmamalıdır.
    ///
    /// <see cref="OnboardingSettings.Status"/> değerine BİLEREK dokunulmaz: yarım kalmış bir
    /// onboarding'de linkin yeniden gönderilmesi, kullanıcının o ana kadarki ilerlemesini
    /// silmemelidir.
    /// </summary>
    public virtual async Task<string> IssueAsync(Guid tenantId, TimeSpan? lifetime = null)
    {
        var rawToken = GenerateRawToken();
        var expiresAt = Clock.Now.Add(lifetime ?? DefaultLifetime);

        await _settingManager.SetForTenantAsync(tenantId, OnboardingSettings.InviteTokenHash, ComputeHash(rawToken));
        await _settingManager.SetForTenantAsync(tenantId, OnboardingSettings.InviteExpiresAt, FormatTime(expiresAt));
        await _settingManager.SetForTenantAsync(tenantId, OnboardingSettings.InviteConsumedAt, null);

        return rawToken;
    }

    /// <summary>
    /// Ham token'ı MEVCUT kiracıya karşı doğrular. Kiracı yalnızca hostname'den çözülür
    /// (bkz. REST-235/REST-245) - bu metot hangi kiracıya bakacağını kendisi seçmez.
    ///
    /// Kontrol SIRASI bilinçli: hash uyuşmazlığı, süre/tüketilme durumundan ÖNCE değerlendirilir.
    /// Böylece yanlış bir token ile gelen taraf, o kiracıda bekleyen bir davet olup olmadığını
    /// yanıt farkından anlayamaz.
    /// </summary>
    public virtual async Task<OnboardingInviteValidationResult> ValidateAsync(string rawToken)
    {
        var tenantId = GetCurrentTenantIdOrThrow();

        var storedHash = await GetSettingAsync(tenantId, OnboardingSettings.InviteTokenHash);
        if (storedHash.IsNullOrWhiteSpace())
        {
            return OnboardingInviteValidationResult.NotIssued;
        }

        if (!MatchesStoredHash(rawToken, storedHash))
        {
            return OnboardingInviteValidationResult.Mismatch;
        }

        var consumedAt = await GetSettingAsync(tenantId, OnboardingSettings.InviteConsumedAt);
        if (!consumedAt.IsNullOrWhiteSpace())
        {
            return OnboardingInviteValidationResult.AlreadyConsumed;
        }

        var expiresAt = await GetSettingAsync(tenantId, OnboardingSettings.InviteExpiresAt);
        if (!TryParseTime(expiresAt, out var expiresAtValue) || expiresAtValue <= Clock.Now)
        {
            return OnboardingInviteValidationResult.Expired;
        }

        return OnboardingInviteValidationResult.Valid;
    }

    /// <summary>
    /// Token'ın tek kullanımını harcar ve akışı başlatır. <see cref="ValidateAsync"/>
    /// <see cref="OnboardingInviteValidationResult.Valid"/> döndükten SONRA çağrılmalıdır.
    /// </summary>
    public virtual async Task ConsumeAsync()
    {
        var tenantId = GetCurrentTenantIdOrThrow();

        await _settingManager.SetForTenantAsync(tenantId, OnboardingSettings.InviteConsumedAt, FormatTime(Clock.Now));
        await _settingManager.SetForTenantAsync(tenantId, OnboardingSettings.Status, nameof(OnboardingStatus.InProgress));
    }

    /// <summary>
    /// bkz. REST-268 - host tarafının davet üretme yolu: politikayı uygular, sonra token verir.
    ///
    /// Onboarding'i TAMAMLAMIŞ bir kiracıya yeniden davet gönderilemez; aksi halde tek kullanımlık
    /// link, kurulmuş bir hesaba giriş yolu açan kalıcı bir arka kapıya dönüşürdü.
    ///
    /// Yeni token üretmek öncekini kendiliğinden geçersiz kılar (hash üzerine yazılır) - "yeniden
    /// gönder" ve "linki kopyala" bu yüzden aynı mekanizmayı kullanır.
    /// </summary>
    public virtual async Task<OnboardingInvite> IssueForInviteAsync(Guid tenantId, TimeSpan? lifetime = null)
    {
        var status = await GetSettingAsync(tenantId, OnboardingSettings.Status);
        if (string.Equals(status, nameof(OnboardingStatus.Completed), StringComparison.Ordinal))
        {
            throw new BusinessException(SharedErrorCodes.OnboardingAlreadyCompleted);
        }

        // bkz. REST-275 - kiracıyı "yeni dünyada doğdu" diye İŞARETLE. Durum hiç yazılmamış
        // kalırsa, geriye dönük muafiyet (OnboardingStatusBackfiller) onu bu özellikten önce
        // oluşmuş sanıp kurulumu tamamlanmış işaretler ve wizard hiç gösterilmez.
        //
        // Yalnızca YAZILMAMIŞSA yazılır: yarım kalmış bir onboarding'de linkin yeniden
        // gönderilmesi ilerlemeyi (InProgress) geri almamalı.
        if (status == null)
        {
            // forceToSet ZORUNLU: ABP, yazılan değer ayarın VARSAYILANINA eşitse satırı saklamak
            // yerine SİLER. NotStarted da varsayılan olduğu için, bu bayrak olmadan işaret hiç
            // yazılmaz; kiracı "durumu hiç yazılmamış" görünür ve geriye dönük muafiyet onu
            // kurulumu tamamlanmış sanar - yani wizard hiç gösterilmez. Ölçülerek bulundu
            // (bkz. OnboardingStatusBackfiller_Tests.A_Newly_Invited_Tenant_Should_Never_Be_Exempted).
            await _settingManager.SetForTenantAsync(
                tenantId,
                OnboardingSettings.Status,
                nameof(OnboardingStatus.NotStarted),
                forceToSet: true);
        }

        var effectiveLifetime = lifetime ?? DefaultLifetime;
        var rawToken = await IssueAsync(tenantId, effectiveLifetime);

        return new OnboardingInvite(rawToken, Clock.Now.Add(effectiveLifetime));
    }

    /// <summary>
    /// Bekleyen daveti iptal eder. Kiracı kimliğini parametre alır çünkü çağıran host tarafıdır
    /// (kiracı yeniden davet edilirken) - o bağlamda CurrentTenant hedef kiracı DEĞİLDİR.
    /// </summary>
    public virtual async Task RevokeAsync(Guid tenantId)
    {
        await _settingManager.SetForTenantAsync(tenantId, OnboardingSettings.InviteTokenHash, null);
        await _settingManager.SetForTenantAsync(tenantId, OnboardingSettings.InviteExpiresAt, null);
        await _settingManager.SetForTenantAsync(tenantId, OnboardingSettings.InviteConsumedAt, null);
    }

    private static string GenerateRawToken()
    {
        return Base64Url.EncodeToString(RandomNumberGenerator.GetBytes(TokenByteLength));
    }

    private static string ComputeHash(string rawToken)
    {
        return Convert.ToBase64String(SHA256.HashData(Encoding.UTF8.GetBytes(rawToken)));
    }

    /// <summary>Sabit zamanlı karşılaştırma - hash'in kaçıncı byte'ında ayrıştığı süreden okunamasın.</summary>
    private static bool MatchesStoredHash(string rawToken, string storedHash)
    {
        Span<byte> storedBytes = stackalloc byte[SHA256.HashSizeInBytes];
        if (!Convert.TryFromBase64String(storedHash, storedBytes, out var written) || written != SHA256.HashSizeInBytes)
        {
            return false;
        }

        Span<byte> candidateBytes = stackalloc byte[SHA256.HashSizeInBytes];
        SHA256.HashData(Encoding.UTF8.GetBytes(rawToken ?? string.Empty), candidateBytes);

        return CryptographicOperations.FixedTimeEquals(storedBytes, candidateBytes);
    }

    /// <summary>
    /// Zaman değerleri round-trip ("O") biçiminde yazılır ve DAİMA <c>Clock.Now</c> ile
    /// karşılaştırılır. Uygulama AbpClockOptions.Kind'ı ayarlamadığı için Clock.Now
    /// <see cref="DateTimeKind.Unspecified"/> üretir; araya UTC dönüşümü sokmak yerel/UTC
    /// karışmasına yol açardı - bu yüzden yazan da okuyan da aynı saat kaynağını kullanır.
    /// </summary>
    private static string FormatTime(DateTime value)
    {
        return value.ToString("O", CultureInfo.InvariantCulture);
    }

    private static bool TryParseTime(string? value, out DateTime result)
    {
        return DateTime.TryParse(
            value,
            CultureInfo.InvariantCulture,
            DateTimeStyles.RoundtripKind,
            out result);
    }

    /// <summary>
    /// Ayarlar tek tek ve <c>fallback: false</c> ile okunur: token'a ait bir değerin global
    /// (host) seviyesinden düşmesi mümkün olmamalı - yalnızca kiracının kendi satırı geçerlidir.
    ///
    /// DİKKAT: ABP'de GetOrNullForTenantAsync(name, tenantId) ile SetForTenantAsync(tenantId, name)
    /// parametre sırası TERS. Okuma tek bir yerden geçsin diye bu sarmalayıcı var.
    /// </summary>
    private Task<string?> GetSettingAsync(Guid tenantId, string name)
    {
        return _settingManager.GetOrNullForTenantAsync(name, tenantId, fallback: false);
    }

    private Guid GetCurrentTenantIdOrThrow()
    {
        return CurrentTenant.Id ?? throw new BusinessException(SharedErrorCodes.OnboardingTenantRequired);
    }
}
