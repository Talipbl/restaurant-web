using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Restaurant.Devices.Identity;
using Restaurant.Shared.Data;
using Restaurant.Sync.Dtos;
using Restaurant.Sync.Entities;
using Restaurant.Sync.Runtime;
using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Volo.Abp.DependencyInjection;
using Volo.Abp.MultiTenancy;

namespace Restaurant.Sync.Bootstrap;

/// <summary>
/// bkz. REST-319 Faz 6 - kutunun başlangıç aktarımını baştan sona yürüten orkestratör.
///
/// <para>
/// Sıra <b>zorunlu</b> ve gerekçesi kararlarda: kimlik ile katalog pakete girmez, kendi
/// kanallarıyla gelir. Paket önce uygulanıp sonra bu kanallar beklenseydi kutu eksik kullanıcı
/// veya katalogla "veri tamam" görünebilirdi. Bu yüzden önce iki snapshot SONUNA kadar
/// koşturulur, sonra paket uygulanır, en sonunda rapor verilir.
/// </para>
///
/// <para>
/// <b>Hazır olduğuna kutu karar vermez.</b> Rapor buluta gider; <c>Ready</c> kararını bulut
/// manifest ve kapsam kayıt defteriyle karşılaştırarak verir. Kutunun kendini hazır ilan etmesi
/// eksik bir paketle şubeyi satışa açabilirdi.
/// </para>
/// </summary>
public class BootstrapOrchestrator : ITransientDependency
{
    private readonly IBranchBoxIdentityStore _identityStore;
    private readonly IdentitySyncService _identitySyncService;
    private readonly CatalogSyncService _catalogSyncService;
    private readonly BootstrapImportService _importService;
    private readonly IBootstrapClient _client;
    private readonly BootstrapSyncOptions _options;
    private readonly ICurrentTenant _currentTenant;
    private readonly ICurrentOrganizationUnit _currentOrganizationUnit;

    public ILogger<BootstrapOrchestrator> Logger { get; set; }

    public BootstrapOrchestrator(
        IBranchBoxIdentityStore identityStore,
        IdentitySyncService identitySyncService,
        CatalogSyncService catalogSyncService,
        BootstrapImportService importService,
        IBootstrapClient client,
        IOptions<BootstrapSyncOptions> options,
        ICurrentTenant currentTenant,
        ICurrentOrganizationUnit currentOrganizationUnit)
    {
        _identityStore = identityStore;
        _identitySyncService = identitySyncService;
        _catalogSyncService = catalogSyncService;
        _importService = importService;
        _client = client;
        _options = options.Value;
        _currentTenant = currentTenant;
        _currentOrganizationUnit = currentOrganizationUnit;

        Logger = NullLogger<BootstrapOrchestrator>.Instance;
    }

    public virtual async Task<BootstrapOrchestrationResult> RunOnceAsync(CancellationToken cancellationToken = default)
    {
        if (!_options.IsConfigured)
        {
            return BootstrapOrchestrationResult.NotConfigured();
        }

        var identity = await _identityStore.ReadAsync(cancellationToken);

        if (identity == null)
        {
            return BootstrapOrchestrationResult.NotProvisioned();
        }

        if (identity.IsRevoked)
        {
            return BootstrapOrchestrationResult.Revoked();
        }

        // Aktivasyon beklenmiyorsa aktarım ya bitmiştir ya da bu kutu eski davranışla
        // provizyonlanmıştır; her iki hâlde de yapılacak bir şey yok.
        if (!identity.ActivationPending)
        {
            return BootstrapOrchestrationResult.NotNeeded();
        }

        // bkz. REST-320 - tur, kutunun kiracı ve şube bağlamında koşmak ZORUNDA. Arka plan
        // worker'ında ortamda ne kiracı ne şube var; bağlam kurulmazsa koşu kaydının kendisi
        // IMultiOrganizationUnit filtresine takılıp GÖRÜNMEZ oluyor. Belirti yanıltıcıydı:
        // "aynı paket için ikinci koşu açılmaz" kuralı sessizce çalışmıyor, her tur yeni koşu
        // eklemeye çalışıyor ve unique index'e (TenantId, PackageId) çarpıyordu; hata yolunda
        // durumu yazan MarkRunFailedAsync de aynı sebeple koşuyu bulamayıp ASIL istisnayı
        // örtüyordu. Kiracı ayrıca koşu satırına da yazılır — kutuda TenantId null kalmamalı.
        using (_currentTenant.Change(NormalizeTenantId(identity.TenantId)))
        {
            _currentOrganizationUnit.Change(identity.OrganizationUnitId);

            return await RunChannelsAsync(identity, cancellationToken);
        }
    }

    private async Task<BootstrapOrchestrationResult> RunChannelsAsync(
        BranchBoxIdentity identity,
        CancellationToken cancellationToken)
    {
        var isIdentityComplete = await RunIdentityChannelToCompletionAsync(cancellationToken);
        var isCatalogComplete = await RunCatalogChannelToCompletionAsync(cancellationToken);

        var run = await _importService.RunAsync(
            identity.BoxId,
            NormalizeTenantId(identity.TenantId),
            identity.OrganizationUnitId,
            cancellationToken);

        var result = await _client.ReportCompletionAsync(
            BuildCompletion(run, isIdentityComplete, isCatalogComplete), cancellationToken);

        if (result.IsReady)
        {
            Logger.LogInformation(
                "Başlangıç aktarımı tamamlandı; kutu Ready. Paket: {PackageId}", run.PackageId);

            return BootstrapOrchestrationResult.Ready(run.PackageId);
        }

        Logger.LogError(
            "Bulut başlangıç aktarımını yeterli bulmadı: {FailureCode}. Eksik bölümler: {MissingSections}",
            result.FailureCode,
            result.MissingSections.Count == 0 ? "-" : string.Join(", ", result.MissingSections));

        return BootstrapOrchestrationResult.Rejected(result.FailureCode, run.PackageId);
    }

    /// <summary>
    /// Kimlik kanalını snapshot bitene kadar koşturur. Başarılı bir tur BİTMİŞ bir snapshot
    /// demek değildir: tur sayfa sınırına takılmış olabilir (<c>HasMore</c>).
    /// </summary>
    private async Task<bool> RunIdentityChannelToCompletionAsync(CancellationToken cancellationToken)
    {
        for (var round = 0; round < _options.MaxIdentityRounds; round++)
        {
            var result = await _identitySyncService.RunOnceAsync(cancellationToken);

            if (!result.IsSuccess)
            {
                Logger.LogWarning(
                    "Başlangıç aktarımı sırasında kimlik kanalı tamamlanamadı: {Error}", result.Error);

                return false;
            }

            if (!result.HasMore)
            {
                return true;
            }
        }

        Logger.LogWarning(
            "Kimlik kanalı {Rounds} turda bitmedi; aktarım eksik kimlikle raporlanacak.",
            _options.MaxIdentityRounds);

        return false;
    }

    /// <summary>
    /// Katalog pakete girmediği için ilk tam snapshot'ın sonuna gelmek Ready önkoşuludur.
    /// </summary>
    private async Task<bool> RunCatalogChannelToCompletionAsync(CancellationToken cancellationToken)
    {
        for (var round = 0; round < _options.MaxCatalogRounds; round++)
        {
            var result = await _catalogSyncService.RunOnceAsync(cancellationToken);

            if (!result.IsSuccess)
            {
                Logger.LogWarning(
                    "Başlangıç aktarımı sırasında katalog kanalı tamamlanamadı: {Error}", result.Error);

                return false;
            }

            if (!result.HasMore)
            {
                return true;
            }
        }

        Logger.LogWarning(
            "Katalog kanalı {Rounds} turda bitmedi; aktarım eksik katalogla raporlanacak.",
            _options.MaxCatalogRounds);

        return false;
    }

    private static BootstrapCompletionDto BuildCompletion(
        BootstrapRun run,
        bool isIdentityComplete,
        bool isCatalogComplete)
    {
        return new BootstrapCompletionDto
        {
            // BoxId ve Credential'ı istemci çağrı anında yazar; rapor üretimi sırrı hiç görmez.
            PackageId = run.PackageId,
            IsIdentityComplete = isIdentityComplete,
            IsCatalogComplete = isCatalogComplete,
            Sections = run.Checkpoints
                .Where(x => x.IsApplied)
                .Select(x => new BootstrapSectionReportDto
                {
                    Name = x.SectionName,
                    AppliedRecordCount = x.AppliedRecordCount
                })
                .ToList()
        };
    }

    /// <summary>
    /// Host kiracısında (tek kiracılı kurulum) kimlik dosyası boş GUID taşır; manifest ise
    /// <c>null</c> bekler. İkisini eşitlemezsek kapsam karşılaştırması yanlış yere düşer.
    /// </summary>
    private static Guid? NormalizeTenantId(Guid tenantId) => tenantId == Guid.Empty ? null : tenantId;
}

/// <summary>Bir aktarım turunun sonucu; döngü beklemesini buna göre ayarlar.</summary>
public sealed class BootstrapOrchestrationResult
{
    public BootstrapOrchestrationStatus Status { get; private init; }

    public Guid? PackageId { get; private init; }

    /// <summary>Reddedildiyse bulutun verdiği maskelenmiş sebep kodu.</summary>
    public string? FailureCode { get; private init; }

    public static BootstrapOrchestrationResult NotConfigured() =>
        new() { Status = BootstrapOrchestrationStatus.NotConfigured };

    public static BootstrapOrchestrationResult NotProvisioned() =>
        new() { Status = BootstrapOrchestrationStatus.NotProvisioned };

    public static BootstrapOrchestrationResult Revoked() =>
        new() { Status = BootstrapOrchestrationStatus.Revoked };

    public static BootstrapOrchestrationResult NotNeeded() =>
        new() { Status = BootstrapOrchestrationStatus.NotNeeded };

    public static BootstrapOrchestrationResult Ready(Guid packageId) =>
        new() { Status = BootstrapOrchestrationStatus.Ready, PackageId = packageId };

    public static BootstrapOrchestrationResult Rejected(string? failureCode, Guid packageId) =>
        new()
        {
            Status = BootstrapOrchestrationStatus.Rejected,
            FailureCode = failureCode,
            PackageId = packageId
        };
}

public enum BootstrapOrchestrationStatus
{
    /// <summary>Bulut adresi verilmemiş; kanal kapalı.</summary>
    NotConfigured,

    /// <summary>Kutu henüz provizyonlanmamış; enrollment bekleniyor.</summary>
    NotProvisioned,

    /// <summary>Kutunun kimliği iptal edilmiş.</summary>
    Revoked,

    /// <summary>Aktarım beklenmiyor (kutu zaten aktif).</summary>
    NotNeeded,

    /// <summary>Paket uygulandı ve bulut kutuyu Ready saydı; aktivasyon bekleniyor.</summary>
    Ready,

    /// <summary>Bulut raporu yeterli bulmadı; kutu Failed.</summary>
    Rejected
}
