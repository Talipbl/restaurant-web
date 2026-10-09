using Microsoft.Extensions.Logging;
using Restaurant.Shared.Sync;
using Restaurant.Sync.Dtos;
using Restaurant.Sync.Entities;
using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Security.Cryptography;
using System.Threading;
using System.Threading.Tasks;
using Volo.Abp;
using Volo.Abp.DependencyInjection;
using Volo.Abp.Domain.Repositories;
using Volo.Abp.Guids;
using Volo.Abp.Timing;
using Volo.Abp.Uow;

namespace Restaurant.Sync.Bootstrap;

/// <summary>
/// Kutunun başlangıç paketini uygulayan motor.
///
/// <para>
/// Motor <b>bölüm-agnostiktir</b>: neyin nasıl yazılacağını bölüm importer'ları bilir, motor
/// sözleşme doğrulamasını, indirmeyi, özet kontrolünü, atomik grupları ve checkpoint'i yapar.
/// </para>
///
/// <para>
/// <b>Dayanıklılık sözleşmesi</b>: işlem her zaman son DOĞRULANMIŞ
/// checkpoint'ten devam eder. Uygulanmış bölüm tekrar uygulanmaz; yarım kalmış bölüm baştan
/// uygulanır. Aynı paketin ikinci kez işlenmesi duplicate kayıt veya yan etki üretmez.
/// </para>
/// </summary>
public class BootstrapImportService : ITransientDependency
{
    private readonly IBootstrapClient _client;
    private readonly IEnumerable<IBootstrapSectionImporter> _importers;
    private readonly RowSectionImporter _rowImporter;
    private readonly IRepository<BootstrapRun, Guid> _runRepository;
    private readonly IBootstrapSchemaVersionProvider _schemaVersionProvider;
    private readonly IUnitOfWorkManager _unitOfWorkManager;
    private readonly IGuidGenerator _guidGenerator;
    private readonly IClock _clock;
    private readonly ILogger<BootstrapImportService> _logger;

    public BootstrapImportService(
        IBootstrapClient client,
        IEnumerable<IBootstrapSectionImporter> importers,
        RowSectionImporter rowImporter,
        IRepository<BootstrapRun, Guid> runRepository,
        IBootstrapSchemaVersionProvider schemaVersionProvider,
        IUnitOfWorkManager unitOfWorkManager,
        IGuidGenerator guidGenerator,
        IClock clock,
        ILogger<BootstrapImportService> logger)
    {
        _client = client;
        _importers = importers;
        _rowImporter = rowImporter;
        _runRepository = runRepository;
        _schemaVersionProvider = schemaVersionProvider;
        _unitOfWorkManager = unitOfWorkManager;
        _guidGenerator = guidGenerator;
        _clock = clock;
        _logger = logger;
    }

    /// <summary>
    /// Paketi indirir, doğrular ve uygular. Kutunun kimliği <paramref name="branchBoxId"/> ve
    /// <paramref name="organizationUnitId"/> ile verilir; bunlar yerel yapılandırmadan gelir ve
    /// manifestteki değerlerle KARŞILAŞTIRILIR — eşleşmezse kalıcı güvenlik hatasıdır.
    /// </summary>
    public virtual async Task<BootstrapRun> RunAsync(
        Guid branchBoxId,
        Guid? tenantId,
        Guid organizationUnitId,
        CancellationToken cancellationToken = default)
    {
        var manifest = await _client.GetManifestAsync(cancellationToken);

        EnsureManifestIsApplicable(manifest, branchBoxId, tenantId, organizationUnitId);
        await EnsureSchemaMatchesAsync(manifest);

        var run = await GetOrCreateRunAsync(manifest, branchBoxId, organizationUnitId);

        // Tamamlanmış paket yeniden çalıştırılırsa hiçbir şey yapılmaz. "Aynı paketin ikinci kez
        // uygulanması duplicate kayıt veya yan etki üretmez" yalnız bölüm
        // atlamayla değil, koşunun kendisinin idempotent olmasıyla sağlanır — kutu yeniden
        // başladığında elindeki manifest hâlâ aynı pakete işaret ediyor olabilir.
        if (run.Status == BootstrapRunStatus.Completed)
        {
            return run;
        }

        try
        {
            await ApplySectionsAsync(run, manifest, tenantId, cancellationToken);

            await CompleteRunAsync(run.Id);

            return await _runRepository.GetAsync(run.Id);
        }
        catch (Exception exception)
        {
            // Hata yolunda yazılan durum, çağıranın iş birimi geri alınırsa kaybolur; kendi iş
            // biriminde yazılıyor (bkz. CLAUDE.md → UoW geri alması sayaç/audit yutar).
            await MarkRunFailedAsync(run.Id, exception);
            throw;
        }
    }

    /* ========================================
     * SÖZLEŞME DOĞRULAMASI
     * ======================================== */

    /// <summary>
    /// Paket <b>uygulanmadan önce</b> reddedilir: yarım uygulanmış bir paket yerel veriyi
    /// tanımsız bir hâlde bırakır.
    /// </summary>
    private static void EnsureManifestIsApplicable(
        BranchBootstrapManifestDto manifest,
        Guid branchBoxId,
        Guid? tenantId,
        Guid organizationUnitId)
    {
        // Okuyucu sürümü bildiren bulut, taşıma biçimi değişmeden artan sürümleri kutuya kabul ettirir.
        // Kutunun taşıma biçiminden eski bir paket (sürümü kutunun okuyucu sürümünün altında) okunamaz.
        // Alanı bilmeyen bulutta (0) sürümler birebir eşit olmak zorundadır.
        var isReadable = manifest.MinReaderProtocolVersion > 0
            ? manifest.MinReaderProtocolVersion <= BootstrapProtocol.Version
                && manifest.ProtocolVersion >= BootstrapProtocol.MinReaderVersion
            : manifest.ProtocolVersion == BootstrapProtocol.Version;

        if (!isReadable)
        {
            throw new BusinessException(SyncErrorCodes.BootstrapProtocolMismatch)
                .WithData("PackageVersion", manifest.ProtocolVersion)
                .WithData("SupportedVersion", BootstrapProtocol.Version);
        }

        // Yanlış kutuya/şubeye/kiracıya ait paket KALICI güvenlik hatasıdır; yeniden denenmez.
        if (manifest.BranchBoxId != branchBoxId
            || manifest.OrganizationUnitId != organizationUnitId
            || manifest.TenantId != tenantId)
        {
            throw new BusinessException(SyncErrorCodes.BootstrapPackageScopeMismatch)
                .WithData("PackageId", manifest.PackageId)
                .WithData("ExpectedBranchBoxId", branchBoxId)
                .WithData("ExpectedOrganizationUnitId", organizationUnitId);
        }
    }

    private async Task EnsureSchemaMatchesAsync(BranchBootstrapManifestDto manifest)
    {
        // Şema sürümü EF migration geçmişinden, yani bir DbContext üzerinden
        // okunuyor; ABP DbContext'i iş birimi DIŞINDA kurmayı reddediyor. Import, arka plan
        // worker'ının turundan çağrıldığı için ortamda iş birimi YOKTUR: kontrol
        // "A DbContext can only be created inside a unit of work!" ile düşüyor ve aktarım daha
        // ilk adımda hiç başlayamıyordu. Testlerde görünmedi çünkü onlar RunAsync'i kendi
        // WithUnitOfWorkAsync sarmalayıcılarının içinden çağırıyor.
        //
        // Salt okuma: transaction açılmıyor.
        string localSchema;

        using (var uow = _unitOfWorkManager.Begin(requiresNew: true, isTransactional: false))
        {
            localSchema = await _schemaVersionProvider.GetAsync();
            await uow.CompleteAsync();
        }

        // İki taraf da "bilinmiyor" diyorsa (test/geliştirme veritabanı) kontrol geçer; aksi
        // hâlde sürümler birebir aynı olmalıdır - tek migration seti kararının karşılığı.
        if (localSchema == BootstrapSchemaVersion.Unknown
            && manifest.SchemaVersion == BootstrapSchemaVersion.Unknown)
        {
            return;
        }

        if (!string.Equals(localSchema, manifest.SchemaVersion, StringComparison.Ordinal))
        {
            throw new BusinessException(SyncErrorCodes.BootstrapSchemaMismatch)
                .WithData("PackageSchemaVersion", manifest.SchemaVersion)
                .WithData("LocalSchemaVersion", localSchema);
        }
    }

    /* ========================================
     * UYGULAMA
     * ======================================== */

    private async Task ApplySectionsAsync(
        BootstrapRun run,
        BranchBootstrapManifestDto manifest,
        Guid? tenantId,
        CancellationToken cancellationToken)
    {
        var importers = _importers.ToDictionary(x => x.SectionName, StringComparer.Ordinal);
        var context = new BootstrapImportContext(
            run.Id, manifest.PackageId, manifest.BranchBoxId, tenantId, manifest.OrganizationUnitId);

        // FK bağımlılık grupları sırayla ve her biri KENDİ transaction'ında uygulanır. Tek uzun
        // transaction, bir yıllık geçmişte kilit süresi ve log büyümesi nedeniyle sürdürülemez.
        foreach (var group in manifest.Sections
                     .OrderBy(x => x.AtomicGroup)
                     .ThenBy(x => x.Sequence)
                     .GroupBy(x => x.AtomicGroup))
        {
            await ApplyAtomicGroupAsync(run.Id, context, group.ToList(), importers, cancellationToken);
        }
    }

    private async Task ApplyAtomicGroupAsync(
        Guid runId,
        BootstrapImportContext context,
        IReadOnlyList<BranchBootstrapSectionManifestDto> sections,
        IReadOnlyDictionary<string, IBootstrapSectionImporter> importers,
        CancellationToken cancellationToken)
    {
        // İçerik transaction'ın DIŞINDA indiriliyor: ağ beklemesi boyunca veritabanı kilidi
        // tutmak, yavaş bir hattı veritabanı sorununa çevirirdi.
        var payloads = new Dictionary<string, (BranchBootstrapSectionManifestDto Section, byte[] Content)>(
            StringComparer.Ordinal);

        foreach (var section in sections)
        {
            if (await IsSectionAppliedAsync(runId, section.Name))
            {
                continue;
            }

            // Her bölümün bir uygulayıcısı VAR: özel importer yoksa genel satır importer'ı
            // devreye girer ve paketteki tipleri kapsam kayıt defterine karşı doğrular.
            payloads[section.Name] = (section, await DownloadAndVerifyAsync(runId, section, context, cancellationToken));
        }

        if (payloads.Count == 0)
        {
            return;
        }

        using var uow = _unitOfWorkManager.Begin(requiresNew: true, isTransactional: true);

        // Fiziksel yan etkiler bastırılır: geçmiş bir siparişi yazmak fiş bastırmamalı, stok
        // tüketmemeli, buluta komut göndermemelidir (bkz. BootstrapImportScope).
        using (BootstrapImportScope.Begin())
        {
            foreach (var (section, content) in payloads.Values.OrderBy(x => x.Section.Sequence))
            {
                var applied = importers.TryGetValue(section.Name, out var specific)
                    ? await specific.ImportAsync(context, content, cancellationToken)
                    : await _rowImporter.ImportAsync(section.Name, context, content, cancellationToken);

                EnsureRecordCountMatches(section, applied);

                await RecordSectionAppliedAsync(runId, section.Name, applied);
            }
        }

        await uow.CompleteAsync();
    }

    /// <summary>
    /// Manifestteki sayı ile fiilen yazılan sayı tutmalı. Tutmuyorsa grup
    /// transaction'ı geri alınır — eksik uygulanmış bir bölümle devam etmek, doğrulamayı
    /// sonraya erteleyip yanlış veriyle Ready vermek olurdu.
    /// </summary>
    private static void EnsureRecordCountMatches(BranchBootstrapSectionManifestDto section, long applied)
    {
        if (applied != section.RecordCount)
        {
            throw new BusinessException(SyncErrorCodes.BootstrapRecordCountMismatch)
                .WithData("Section", section.Name)
                .WithData("ExpectedRecordCount", section.RecordCount)
                .WithData("AppliedRecordCount", applied);
        }
    }

    /* ========================================
     * İNDİRME ve ÖZET DOĞRULAMASI
     * ======================================== */

    private async Task<byte[]> DownloadAndVerifyAsync(
        Guid runId,
        BranchBootstrapSectionManifestDto section,
        BootstrapImportContext context,
        CancellationToken cancellationToken)
    {
        using var buffer = new MemoryStream();

        for (var index = 0; index < section.ChunkCount; index++)
        {
            var chunk = await _client.GetChunkAsync(
                context.PackageId, section.Name, index, cancellationToken);

            // Sırası bozuk veya başka bölüme ait chunk uygulanmaz.
            if (chunk.ChunkIndex != index
                || !string.Equals(chunk.SectionName, section.Name, StringComparison.Ordinal)
                || chunk.PackageId != context.PackageId)
            {
                throw new BusinessException(SyncErrorCodes.BootstrapHashMismatch)
                    .WithData("Section", section.Name)
                    .WithData("ExpectedChunkIndex", index)
                    .WithData("ReceivedChunkIndex", chunk.ChunkIndex);
            }

            await buffer.WriteAsync(chunk.Content, cancellationToken);

            await RecordChunkDownloadedAsync(runId, section.Name, index);
        }

        var content = buffer.ToArray();

        // Bozuk veya değiştirilmiş içerik UYGULANMAZ.
        var digest = Convert.ToBase64String(SHA256.HashData(content));

        if (!string.Equals(digest, section.Sha256, StringComparison.Ordinal))
        {
            throw new BusinessException(SyncErrorCodes.BootstrapHashMismatch)
                .WithData("Section", section.Name);
        }

        return Decompress(content);
    }

    private static byte[] Decompress(byte[] compressed)
    {
        using var input = new MemoryStream(compressed);
        using var gzip = new GZipStream(input, CompressionMode.Decompress);
        using var output = new MemoryStream();

        gzip.CopyTo(output);

        return output.ToArray();
    }

    /* ========================================
     * KOŞU DURUMU
     * ======================================== */

    /// <summary>
    /// Aynı paket için ikinci koşu AÇILMAZ; mevcut koşu son doğrulanmış checkpoint'ten devam eder.
    /// </summary>
    private async Task<BootstrapRun> GetOrCreateRunAsync(
        BranchBootstrapManifestDto manifest, Guid branchBoxId, Guid organizationUnitId)
    {
        using var uow = _unitOfWorkManager.Begin(requiresNew: true, isTransactional: false);

        var existing = await _runRepository.FirstOrDefaultAsync(x => x.PackageId == manifest.PackageId);

        if (existing != null)
        {
            // Tamamlanmış koşuya DOKUNULMAZ: Resume() onu istisnayla reddeder ve haklıdır —
            // çağıran zaten hiçbir şey yapmadan dönecek.
            if (existing.Status != BootstrapRunStatus.Completed)
            {
                existing.Resume(_clock.Now);

                // Koşu bu alan eklenmeden önce açılmış olabilir; paket aynı
                // olduğu için manifestteki watermark burada doldurulur.
                existing.EnsureFinalWatermark(manifest.FinalWatermark);
                await _runRepository.UpdateAsync(existing, autoSave: true);
            }

            await uow.CompleteAsync();

            return existing;
        }

        var run = new BootstrapRun(
            _guidGenerator.Create(),
            manifest.PackageId,
            branchBoxId,
            organizationUnitId,
            manifest.ProtocolVersion,
            manifest.SchemaVersion,
            _clock.Now,
            manifest.FinalWatermark);

        await _runRepository.InsertAsync(run, autoSave: true);
        await uow.CompleteAsync();

        return run;
    }

    private async Task<bool> IsSectionAppliedAsync(Guid runId, string sectionName)
    {
        using var uow = _unitOfWorkManager.Begin(requiresNew: true, isTransactional: false);

        var run = await _runRepository.GetAsync(runId);
        var applied = run.IsSectionApplied(sectionName);

        await uow.CompleteAsync();

        return applied;
    }

    /// <summary>
    /// Checkpoint ilerlemesi <b>kendi iş biriminde</b> yazılır: bir sonraki chunk veya bölüm
    /// patlarsa, o ana kadar doğrulanmış ilerleme kaybolmamalıdır — kaybolursa her kesinti
    /// aktarımı baştan başlatır.
    /// </summary>
    private async Task RecordChunkDownloadedAsync(Guid runId, string sectionName, int chunkIndex)
    {
        using var uow = _unitOfWorkManager.Begin(requiresNew: true, isTransactional: false);

        var run = await _runRepository.GetAsync(runId);
        run.GetOrAddCheckpoint(sectionName).RecordDownloadedChunk(chunkIndex);

        await _runRepository.UpdateAsync(run, autoSave: true);
        await uow.CompleteAsync();
    }

    private async Task RecordSectionAppliedAsync(Guid runId, string sectionName, long appliedRecordCount)
    {
        var run = await _runRepository.GetAsync(runId);
        run.GetOrAddCheckpoint(sectionName).MarkApplied(appliedRecordCount, _clock.Now);

        await _runRepository.UpdateAsync(run, autoSave: true);
    }

    private async Task CompleteRunAsync(Guid runId)
    {
        using var uow = _unitOfWorkManager.Begin(requiresNew: true, isTransactional: false);

        var run = await _runRepository.GetAsync(runId);
        run.MarkCompleted(_clock.Now);

        await _runRepository.UpdateAsync(run, autoSave: true);
        await uow.CompleteAsync();
    }

    private async Task MarkRunFailedAsync(Guid runId, Exception exception)
    {
        using var uow = _unitOfWorkManager.Begin(requiresNew: true, isTransactional: false);

        var run = await _runRepository.GetAsync(runId);

        // Maskelenmiş kod: istisna mesajı payload veya kişisel veri taşıyabilir.
        run.MarkFailed(exception is BusinessException business
            ? business.Code ?? "Sync:Bootstrap:Unknown"
            : "Sync:Bootstrap:ImportFailed");

        await _runRepository.UpdateAsync(run, autoSave: true);
        await uow.CompleteAsync();
    }
}
