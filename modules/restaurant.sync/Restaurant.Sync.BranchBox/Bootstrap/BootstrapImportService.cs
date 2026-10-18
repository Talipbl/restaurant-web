using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Restaurant.Shared.Sync;
using Restaurant.Sync.Bootstrap.Payloads;
using Restaurant.Sync.Dtos;
using Restaurant.Sync.Entities;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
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
/// Kutunun başlangıç paketini uygulayan motor. Bölüm-agnostiktir: tipleri ve kapsamı satır importer'ı
/// denetler; motor sözleşmeyi doğrular, bölümü diske indirip özetini kontrol eder
/// (<see cref="BootstrapSectionStaging"/>), partileri ve checkpoint'i yönetir.
///
/// <para>
/// <b>Uygulama birimi partidir:</b> her parti kendi transaction'ında kalıcı olur, bellekte bölümün tamamı
/// değil bir parti durur. Koşu son doğrulanmış checkpoint'ten, yarım bölümde kalıcı olmuş son partiden
/// sonra sürer; aynı paketin ikinci kez işlenmesi duplicate kayıt ya da yan etki üretmez.
/// </para>
/// </summary>
public class BootstrapImportService : ITransientDependency
{
    private readonly IBootstrapClient _client;
    private readonly BootstrapSectionStaging _staging;
    private readonly RowSectionImporter _rowImporter;
    private readonly IEnumerable<IBootstrapPartitionListener> _partitionListeners;
    private readonly IOptions<BootstrapSyncOptions> _options;
    private readonly IRepository<BootstrapRun, Guid> _runRepository;
    private readonly IBootstrapSchemaVersionProvider _schemaVersionProvider;
    private readonly IUnitOfWorkManager _unitOfWorkManager;
    private readonly IGuidGenerator _guidGenerator;
    private readonly IClock _clock;
    private readonly ILogger<BootstrapImportService> _logger;

    public BootstrapImportService(
        IBootstrapClient client,
        BootstrapSectionStaging staging,
        RowSectionImporter rowImporter,
        IEnumerable<IBootstrapPartitionListener> partitionListeners,
        IOptions<BootstrapSyncOptions> options,
        IRepository<BootstrapRun, Guid> runRepository,
        IBootstrapSchemaVersionProvider schemaVersionProvider,
        IUnitOfWorkManager unitOfWorkManager,
        IGuidGenerator guidGenerator,
        IClock clock,
        ILogger<BootstrapImportService> logger)
    {
        _client = client;
        _staging = staging;
        _rowImporter = rowImporter;
        _partitionListeners = partitionListeners;
        _options = options;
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
            // Yarım kalmış eski paketlerin dosyaları disk doldurmasın.
            TryCleanUp(() => _staging.DeleteOtherPackages(manifest.PackageId));

            await ApplySectionsAsync(run, manifest, tenantId, cancellationToken);

            await CompleteRunAsync(run.Id);

            TryCleanUp(() => _staging.DeletePackage(manifest.PackageId));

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
        var context = new BootstrapImportContext(
            run.Id, manifest.PackageId, manifest.BranchBoxId, tenantId, manifest.OrganizationUnitId);

        // Koşu başında bir kez çözülür: koşunun ortasında değişen bir ayar partileri karıştırmasın.
        var partitionSize = BootstrapPartitionSize.Resolve(_options.Value.PartitionSize, _logger);
        _logger.LogInformation(
            "Başlangıç paketi {PackageId} uygulanıyor; parti boyutu {PartitionSize} kök kayıt.",
            manifest.PackageId,
            partitionSize);

        // Bölümler atomik gruba, sonra sıraya göre uygulanır: atomik grup FK bağımlılığına göre uygulama
        // sırasının anahtarıdır; transaction sınırı partidir.
        foreach (var section in manifest.Sections
                     .OrderBy(x => x.AtomicGroup)
                     .ThenBy(x => x.Sequence))
        {
            await ApplySectionAsync(context, section, partitionSize, cancellationToken);
        }
    }

    private async Task ApplySectionAsync(
        BootstrapImportContext context,
        BranchBootstrapSectionManifestDto section,
        int partitionSize,
        CancellationToken cancellationToken)
    {
        var (isApplied, alreadyApplied) = await GetSectionProgressAsync(context.RunId, section.Name);

        if (isApplied)
        {
            return;
        }

        // İçerik transaction'ın DIŞINDA ve diske indiriliyor; özet hiçbir parti yazılmadan önce bütün
        // bölüm için doğrulanır.
        await _staging.DownloadAndVerifyAsync(context.RunId, context.PackageId, section, cancellationToken);

        var applied = alreadyApplied;
        var skipped = 0L;
        var skippedRoots = 0;
        var partitionIndex = 0;
        var partition = new List<BootstrapRootGroup>(Math.Min(partitionSize, 4096));

        await using (var content = _staging.OpenContent(context.PackageId, section.Name, section.ChunkCount))
        {
            await foreach (var group in BootstrapRootGroupStream.ReadAsync(content, section.Name, cancellationToken))
            {
                // Kalıcı olmuş partilerin kök grupları yazılmadan atlanır. Devam noktası parti sayısına
                // değil kayıt toplamına bağlıdır: parti boyutu iki koşu arasında değişse de doğru kalır.
                if (skipped < alreadyApplied)
                {
                    skipped += group.CountRecords();
                    skippedRoots++;

                    if (skipped > alreadyApplied)
                    {
                        throw DivergedProgress(section, alreadyApplied);
                    }

                    if (skipped == alreadyApplied)
                    {
                        partitionIndex = (skippedRoots + partitionSize - 1) / partitionSize;
                    }

                    continue;
                }

                partition.Add(group);

                if (partition.Count == partitionSize)
                {
                    applied = await ApplyPartitionAsync(context, section.Name, partition, partitionIndex++, applied, cancellationToken);
                    partition.Clear();
                }
            }
        }

        if (skipped < alreadyApplied)
        {
            throw DivergedProgress(section, alreadyApplied);
        }

        if (partition.Count > 0)
        {
            applied = await ApplyPartitionAsync(context, section.Name, partition, partitionIndex, applied, cancellationToken);
        }

        // Doğrulama bölüm sonunda, kesintiden önce kalıcı olmuş partiler dâhil bütün partilerin toplamıyla
        // yapılır. Tutmazsa koşu başarısız olur, kalıcı partiler SİLİNMEZ: düzeltme yeni bir paketle yapılır
        // ve yeni paket aynı kayıtların üzerine duplicate üretmeden yazar.
        EnsureRecordCountMatches(section, applied);

        await MarkSectionAppliedAsync(context.RunId, section.Name, applied);

        TryCleanUp(() => _staging.DeleteSection(context.PackageId, section.Name));
    }

    /// <summary>
    /// Bir partiyi kendi transaction'ında yazar; kontrol noktasının toplamı aynı transaction'ın son
    /// yazımıdır. Koşu satırı en son okunup güncellendiği için üzerindeki kilit commit'e kadar kısa sürer
    /// ve durum ucu ile heartbeat beklemez.
    /// </summary>
    private async Task<long> ApplyPartitionAsync(
        BootstrapImportContext context,
        string sectionName,
        IReadOnlyList<BootstrapRootGroup> partition,
        int partitionIndex,
        long appliedBefore,
        CancellationToken cancellationToken)
    {
        var stopwatch = Stopwatch.StartNew();
        BootstrapPartitionInfo info;

        using (var uow = _unitOfWorkManager.Begin(requiresNew: true, isTransactional: true))
        {
            // Fiziksel yan etkiler bastırılır: geçmiş bir siparişi yazmak fiş bastırmamalı, stok
            // tüketmemeli, buluta olay göndermemelidir (bkz. BootstrapImportScope).
            using (BootstrapImportScope.Begin())
            {
                var records = await _rowImporter.ImportPartitionAsync(sectionName, context, partition, cancellationToken);

                info = new BootstrapPartitionInfo(
                    context.RunId, sectionName, partitionIndex, partition.Count, records, appliedBefore + records, stopwatch.Elapsed);

                foreach (var listener in _partitionListeners)
                {
                    await listener.OnPartitionWrittenAsync(info, cancellationToken);
                }

                await RecordPartitionAppliedAsync(context.RunId, sectionName, records);
            }

            await uow.CompleteAsync(cancellationToken);
        }

        info = info with { Elapsed = stopwatch.Elapsed };

        foreach (var listener in _partitionListeners)
        {
            await listener.OnPartitionCommittedAsync(info, cancellationToken);
        }

        return info.SectionAppliedRecordCount;
    }

    /// <summary>
    /// Bölüm sonunda toplam, manifestteki sayıyla tutmalı. Tutmuyorsa bölüm uygulanmış sayılmaz ve
    /// koşu Ready vermez — eksik uygulanmış bir bölümle devam etmek yanlış veriyle Ready vermek olurdu.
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

    /// <summary>
    /// Kontrol noktasının toplamı bir kök grubun ortasına düştü ya da akış toplama ulaşmadan bitti: içerik ile
    /// ilerleme ayrışmıştır, devam edilemez. Koşu <c>Sync:Bootstrap:ImportFailed</c> ile durur; yeni paket gerekir.
    /// </summary>
    private static InvalidOperationException DivergedProgress(BranchBootstrapSectionManifestDto section, long alreadyApplied) =>
        new($"'{section.Name}' bölümünde kalıcı ilerleme ({alreadyApplied} kayıt) içeriğin kök gruplarıyla örtüşmüyor.");

    private void TryCleanUp(Action cleanUp)
    {
        // Aktarım dizininin temizliği koşunun sonucunu değiştirmez; kilitli bir dosya uyarıyla geçilir.
        try
        {
            cleanUp();
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            _logger.LogWarning(exception, "Başlangıç aktarımı dizini temizlenemedi.");
        }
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

    /// <summary>Bölüm uygulandı mı ve kalıcı olmuş partilerin kayıt toplamı.</summary>
    private async Task<(bool IsApplied, long AppliedRecordCount)> GetSectionProgressAsync(Guid runId, string sectionName)
    {
        using var uow = _unitOfWorkManager.Begin(requiresNew: true, isTransactional: false);

        var run = await _runRepository.GetAsync(runId);
        var checkpoint = run.Checkpoints.FirstOrDefault(x => x.SectionName == sectionName);

        await uow.CompleteAsync();

        return (checkpoint?.IsApplied == true, checkpoint?.AppliedRecordCount ?? 0);
    }

    /// <summary>Çağıranın (partinin) iş biriminde yazılır: parti ile toplam birlikte kalıcı olur.</summary>
    private async Task RecordPartitionAppliedAsync(Guid runId, string sectionName, long recordCount)
    {
        var run = await _runRepository.GetAsync(runId);
        run.GetOrAddCheckpoint(sectionName).RecordPartitionApplied(recordCount, _clock.Now);

        await _runRepository.UpdateAsync(run, autoSave: true);
    }

    private async Task MarkSectionAppliedAsync(Guid runId, string sectionName, long appliedRecordCount)
    {
        using var uow = _unitOfWorkManager.Begin(requiresNew: true, isTransactional: false);

        var run = await _runRepository.GetAsync(runId);
        run.GetOrAddCheckpoint(sectionName).MarkApplied(appliedRecordCount, _clock.Now);

        await _runRepository.UpdateAsync(run, autoSave: true);
        await uow.CompleteAsync();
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
