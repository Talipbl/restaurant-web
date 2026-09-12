using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Restaurant.Devices.Identity;
using Restaurant.Sync.Dtos;
using Restaurant.Sync.Entities;
using Restaurant.Sync.Runtime;
using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Volo.Abp.DependencyInjection;

namespace Restaurant.Sync.Bootstrap;

/// <summary>
/// bkz. REST-319 Faz 6 - kutunun başlangıç aktarımını baştan sona yürüten orkestratör.
///
/// <para>
/// Sıra <b>zorunlu</b> ve gerekçesi kararlarda: kimlik (kullanıcı, rol, izin, şube ağacı, PIN)
/// pakete girmez, kendi kanalıyla gelir (karar b). Paket önce uygulanıp sonra kimlik beklenseydi,
/// kutu "veri tamam" görünürken kimse giriş yapamayacaktı. Bu yüzden önce kimlik snapshot'ı
/// SONUNA kadar koşturulur, sonra paket uygulanır, en sonunda rapor verilir.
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
    private readonly BootstrapImportService _importService;
    private readonly IBootstrapClient _client;
    private readonly BootstrapSyncOptions _options;

    public ILogger<BootstrapOrchestrator> Logger { get; set; }

    public BootstrapOrchestrator(
        IBranchBoxIdentityStore identityStore,
        IdentitySyncService identitySyncService,
        BootstrapImportService importService,
        IBootstrapClient client,
        IOptions<BootstrapSyncOptions> options)
    {
        _identityStore = identityStore;
        _identitySyncService = identitySyncService;
        _importService = importService;
        _client = client;
        _options = options.Value;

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

        var isIdentityComplete = await RunIdentityChannelToCompletionAsync(cancellationToken);

        var run = await _importService.RunAsync(
            identity.BoxId,
            NormalizeTenantId(identity.TenantId),
            identity.OrganizationUnitId,
            cancellationToken);

        var result = await _client.ReportCompletionAsync(
            BuildCompletion(run, isIdentityComplete), cancellationToken);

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

    private static BootstrapCompletionDto BuildCompletion(BootstrapRun run, bool isIdentityComplete)
    {
        return new BootstrapCompletionDto
        {
            // BoxId ve Credential'ı istemci çağrı anında yazar; rapor üretimi sırrı hiç görmez.
            PackageId = run.PackageId,
            IsIdentityComplete = isIdentityComplete,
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
