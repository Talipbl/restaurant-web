using Microsoft.Extensions.Logging;
using Restaurant.Devices;
using Restaurant.Devices.Entities;
using Restaurant.Devices.Enums;
using Restaurant.Shared.Organizations;
using Restaurant.Sync.Dtos;
using Restaurant.Sync.Entities;
using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Security.Cryptography;
using System.Threading.Tasks;
using Volo.Abp;
using Volo.Abp.BlobStoring;
using Volo.Abp.Data;
using Volo.Abp.DependencyInjection;
using Volo.Abp.Domain.Repositories;
using Volo.Abp.Domain.Services;
using Volo.Abp.Uow;
using Volo.Abp.MultiTenancy;
using Volo.Abp.Timing;
using Volo.Abp.Users;

namespace Restaurant.Sync.Bootstrap;

/// <summary>
/// Başlangıç paketini üreten motor.
///
/// <para>
/// Motor <b>bölüm-agnostiktir</b>: hangi verinin taşınacağını <see cref="BootstrapSectionRegistry"/>
/// ve bölüm sağlayıcıları bilir, motor yalnız sırayı, sıkıştırmayı, özetlemeyi, chunk'lamayı ve
/// manifesti yapar; yeni bölüm motora dokunmadan eklenir.
/// </para>
///
/// <para>
/// Üretim <b>yeniden denenebilir</b>: aynı kutu için tekrar çağrılması yeni bir paket üretir ve
/// öncekini <c>Expired</c> yapar; cutover kilidi aynı kutu için idempotenttir.
/// </para>
/// </summary>
public class BranchBootstrapPackageBuilder : DomainService
{
    /// <summary>
    /// Chunk boyutu. Küçük tutulmasının sebebi dayanıklılık: ağ kesintisinde kutu son
    /// DOĞRULANMIŞ chunk'tan devam eder, yani kaybedilen iş bir chunk kadardır.
    /// </summary>
    public const int ChunkSizeInBytes = 4 * 1024 * 1024;

    private readonly IRepository<BranchBootstrapPackage, Guid> _packageRepository;
    private readonly IRepository<BranchBox, Guid> _boxRepository;
    private readonly BootstrapSectionRegistry _registry;
    private readonly BootstrapCutoverPreconditionChecker _preconditionChecker;
    private readonly CutoverAuthorizationManager _authorizationManager;
    private readonly BranchOperationStateManager _branchOperationStateManager;
    private readonly IEnumerable<IBootstrapSectionExporter> _exporters;
    private readonly BootstrapExportDefinitions _definitions;
    private readonly IBlobContainer<BootstrapPackageContainer> _blobContainer;
    private readonly IBootstrapSchemaVersionProvider _schemaVersionProvider;
    private readonly IDataFilter _dataFilter;
    private readonly ICurrentTenant _currentTenant;
    private readonly ICurrentUser _currentUser;
    private readonly IUnitOfWorkManager _unitOfWorkManager;
    private readonly ILogger<BranchBootstrapPackageBuilder> _logger;

    public BranchBootstrapPackageBuilder(
        IRepository<BranchBootstrapPackage, Guid> packageRepository,
        IRepository<BranchBox, Guid> boxRepository,
        BootstrapSectionRegistry registry,
        BootstrapCutoverPreconditionChecker preconditionChecker,
        CutoverAuthorizationManager authorizationManager,
        BranchOperationStateManager branchOperationStateManager,
        IEnumerable<IBootstrapSectionExporter> exporters,
        BootstrapExportDefinitions definitions,
        IBlobContainer<BootstrapPackageContainer> blobContainer,
        IBootstrapSchemaVersionProvider schemaVersionProvider,
        IDataFilter dataFilter,
        ICurrentTenant currentTenant,
        ICurrentUser currentUser,
        IUnitOfWorkManager unitOfWorkManager,
        ILogger<BranchBootstrapPackageBuilder> logger)
    {
        _packageRepository = packageRepository;
        _boxRepository = boxRepository;
        _registry = registry;
        _preconditionChecker = preconditionChecker;
        _authorizationManager = authorizationManager;
        _branchOperationStateManager = branchOperationStateManager;
        _exporters = exporters;
        _definitions = definitions;
        _blobContainer = blobContainer;
        _schemaVersionProvider = schemaVersionProvider;
        _dataFilter = dataFilter;
        _currentTenant = currentTenant;
        _currentUser = currentUser;
        _unitOfWorkManager = unitOfWorkManager;
        _logger = logger;
    }

    public virtual async Task<BranchBootstrapPackage> BuildAsync(Guid branchBoxId)
    {
        // Kutu kaydı şube ve kiracı filtresi kapalıyken bulunur; kapsam SONRA, kutunun KENDİ
        // kiracısı ve şubesiyle yeniden kurulur (HostBranchBoxAppService ile aynı desen).
        BranchBox box;
        using (_dataFilter.Disable<IMultiTenant>())
        using (_dataFilter.Disable<IMultiOrganizationUnit>())
        {
            box = await _boxRepository.GetAsync(branchBoxId);
        }

        if (box.Status == BranchBoxStatus.Revoked)
        {
            throw new BusinessException(DevicesErrorCodes.BranchBoxRevoked)
                .WithData("BoxId", branchBoxId);
        }

        using (_currentTenant.Change(box.TenantId))
        using (_dataFilter.Disable<IMultiOrganizationUnit>())
        {
            return await BuildForBoxAsync(box);
        }
    }

    private async Task<BranchBootstrapPackage> BuildForBoxAsync(BranchBox box)
    {
        // 1) Kiracının geçiş onayı OLMADAN host paket üretemez.
        //    Kontrol kilitten ÖNCE, çünkü onaysız bir denemede şubeyi kapatmak anlamsızdır.
        //    Önkoşul (açık sipariş/kasa/gün) onay ANINDA değil BURADA sorulur: gerçek akış
        //    "müdür öğleden sonra onaylar, gece geçiş yapılır" ve önkoşulu onaya bağlamak
        //    pencereyi gereksiz daraltırdı.
        var authorization = await _authorizationManager.FindOpenAsync(box.Id)
            ?? throw new BusinessException(SyncErrorCodes.CutoverAuthorizationMissing)
                .WithData("BoxId", box.Id)
                .WithData("OrganizationUnitId", box.OrganizationUnitId);

        authorization.EnsureBelongsTo(box.OrganizationUnitId, box.Id);

        // Süre de kilitten ÖNCE: süresi dolmuş onayla şubeyi kapatıp paketi ürettikten sonra
        // reddetmek, şubeyi gereksiz yere kilitli bırakırdı.
        authorization.EnsureCanStart(Clock.Now);

        // 2) Geçiş kapalı dönem sınırında yapılır. Kilitten ÖNCE kontrol ediyoruz: kilidi koyup
        //    sonra reddetmek, şubeyi gereksiz yere kapatıp bırakırdı.
        await _preconditionChecker.EnsureSatisfiedAsync(box.OrganizationUnitId);

        // 3) Şube yazmalarını kapat. Bundan sonrası tutarlı bir kesit.
        await _branchOperationStateManager.LockForCutoverAsync(
            box.OrganizationUnitId, box.Id, _currentUser.Id ?? Guid.Empty);

        var baselineWatermark = Clock.Now;

        var package = new BranchBootstrapPackage(
            GuidGenerator.Create(),
            box.Id,
            box.OrganizationUnitId,
            BootstrapProtocol.Version,
            await _schemaVersionProvider.GetAsync(),
            BootstrapProtocol.GzipCompression,
            baselineWatermark,
            baselineWatermark.Add(BranchBootstrapPackageConsts.DefaultLifetime));

        await _packageRepository.InsertAsync(package, autoSave: true);

        try
        {
            await ExportSectionsAsync(package, box, baselineWatermark);

            // 4) Final watermark: baseline'dan sonra üretim boyunca geçen süre de kapsanır.
            //    Kutu delta kanallarının Since damgasını buradan kurar.
            package.MarkReady(Clock.Now);
            await _packageRepository.UpdateAsync(package, autoSave: true);

            // 5) Onay ÜRETİLEN pakete bağlanır. Teknik nedenle paket yeniden
            //    üretilirse AYNI onay yeniden bağlanır; kiracıyı her denemede
            //    yeniden onaya çağırmak, ağ arızası olan bir kurulumda geçişi imkânsız kılardı.
            await _authorizationManager.BindToPackageAsync(box.OrganizationUnitId, box.Id, package.Id);

            await ExpirePreviousPackagesAsync(box.Id, package.Id);

            return package;
        }
        catch (Exception exception)
        {
            // Hata yolunda yazılan durum, çağıranın iş birimi geri alınırsa kaybolur; bu yüzden
            // KENDİ iş biriminde yazılıyor (bkz. CLAUDE.md → UoW geri alması sayaç/audit yutar).
            await MarkPackageFailedAsync(package.Id, exception);
            throw;
        }
    }

    private async Task ExportSectionsAsync(
        BranchBootstrapPackage package,
        BranchBox box,
        DateTime baselineWatermark)
    {
        var exporters = _exporters.ToDictionary(x => x.SectionName, StringComparer.Ordinal);

        foreach (var section in _registry.Sections)
        {
            // Özel exporter (varsa) önce; yoksa tanım kataloğu. İkisi de yoksa bölüm manifestte
            // eksik kalır ve Ready kapısı zorunlu bölümü reddeder.
            var exporter = exporters.GetValueOrDefault(section.Name) ?? _definitions.Find(section.Name);

            if (exporter == null)
            {
                // Bölümün sağlayıcısı yok. ZORUNLU bir bölüm eksikse paket
                // Ready olsa bile kutu doğrulamada takılır; bu yüzden görünür biçimde loglanıyor.
                _logger.LogWarning(
                    "Bootstrap bölümünün sağlayıcısı yok, atlanıyor: {Section} (zorunlu: {IsRequired})",
                    section.Name,
                    section.IsRequired);
                continue;
            }

            var context = new BootstrapExportContext(
                package.Id,
                box.Id,
                box.TenantId,
                box.OrganizationUnitId,
                baselineWatermark,
                HistoryCutoffFor(section, baselineWatermark));

            var (recordCount, compressed) = await ExportCompressedAsync(exporter, context);
            var chunkCount = await WriteChunksAsync(package.Id, section.Name, compressed);

            package.AddOrReplaceSection(new BranchBootstrapPackageSection(
                section.Name,
                section.Sequence,
                section.AtomicGroup,
                section.IsRequired,
                recordCount,
                compressed.Length,
                ComputeHash(compressed),
                chunkCount,
                context.HistoryCutoffUtc));
        }

        await _packageRepository.UpdateAsync(package, autoSave: true);
    }

    /// <summary>
    /// Katalog, reçete ve tanım bölümleri TAM taşınır (pencerelenirse eski
    /// sipariş çözülemez); operasyonel geçmiş yapılandırılabilir pencereye tabidir.
    /// </summary>
    private static DateTime? HistoryCutoffFor(BootstrapSectionView section, DateTime baseline)
    {
        var windowedSections = new[]
        {
            "Orders", "BusinessDays", "CashSessions", "DayEndReports",
            "StockTransactions", "StockDocuments", "StockTransfers", "IngredientCosts",
            "PurchaseOrders", "SupplierReturns", "CostSnapshots"
        };

        return windowedSections.Contains(section.Name, StringComparer.Ordinal)
            ? baseline.AddMonths(-BootstrapHistoryWindow.DefaultMonths)
            : null;
    }

    /// <summary>
    /// Chunk'ları blob'a yazar. Blob adı <c>{packageId}/{section}/{index}</c>: paket, bölüm ve
    /// sıra adın kendisinde durduğu için yanlış chunk'ın yanlış bölüme uygulanması adres
    /// seviyesinde imkânsızdır.
    /// </summary>
    private async Task<int> WriteChunksAsync(Guid packageId, string sectionName, byte[] compressed)
    {
        var chunkCount = Math.Max(1, (int)Math.Ceiling(compressed.Length / (double)ChunkSizeInBytes));

        for (var index = 0; index < chunkCount; index++)
        {
            var offset = index * ChunkSizeInBytes;
            var length = Math.Min(ChunkSizeInBytes, compressed.Length - offset);
            var chunk = new byte[Math.Max(0, length)];

            if (length > 0)
            {
                Array.Copy(compressed, offset, chunk, 0, length);
            }

            await _blobContainer.SaveAsync(
                BlobNameFor(packageId, sectionName, index), chunk, overrideExisting: true);
        }

        return chunkCount;
    }

    public static string BlobNameFor(Guid packageId, string sectionName, int chunkIndex)
        => $"{packageId:N}/{sectionName}/{chunkIndex}";

    private async Task ExpirePreviousPackagesAsync(Guid branchBoxId, Guid currentPackageId)
    {
        var previous = await _packageRepository.GetListAsync(
            x => x.BranchBoxId == branchBoxId && x.Id != currentPackageId);

        foreach (var package in previous.Where(x => x.Status == BootstrapPackageStatus.Ready))
        {
            package.MarkExpired();
            await _packageRepository.UpdateAsync(package, autoSave: true);
        }
    }

    private async Task MarkPackageFailedAsync(Guid packageId, Exception exception)
    {
        using var uow = _unitOfWorkManager.Begin(requiresNew: true, isTransactional: false);
        using (_dataFilter.Disable<IMultiOrganizationUnit>())
        {
            var package = await _packageRepository.GetAsync(packageId);

            // Maskelenmiş kod: istisna mesajı payload veya kişisel veri taşıyabilir, kayda girmez.
            package.MarkFailed(exception is BusinessException business
                ? business.Code ?? "Sync:Bootstrap:Unknown"
                : "Sync:Bootstrap:ExportFailed");

            await _packageRepository.UpdateAsync(package, autoSave: true);
            await uow.CompleteAsync();
        }
    }

    /// <summary>
    /// Bölümü paket biçiminde, kök grup akışı olarak (sözleşme 2) doğrudan sıkıştırıcıya yazar: açılmış
    /// içeriğin bellekte ayrı bir kopyası tutulmaz, yalnız sıkıştırılmış bayt durur. Kayıt sayısını
    /// sağlayıcı içerikten ayrı sayar; kutu ikisini karşılaştırır.
    /// </summary>
    private static async Task<(long RecordCount, byte[] Compressed)> ExportCompressedAsync(
        IBootstrapSectionExporter exporter,
        BootstrapExportContext context)
    {
        using var output = new MemoryStream();
        long recordCount;

        // Sıkıştırma deterministik olmalı: aynı içerik aynı byte'ları vermeli ki yeniden
        // istenen chunk'ın özeti tutsun. GZipStream'in son kullanma/isim alanları yazılmadığı
        // için varsayılan davranış bu koşulu sağlıyor.
        await using (var gzip = new GZipStream(output, CompressionLevel.Optimal, leaveOpen: true))
        {
            recordCount = await exporter.ExportForPackageAsync(context, gzip);
        }

        return (recordCount, output.ToArray());
    }

    private static string ComputeHash(byte[] content)
        => Convert.ToBase64String(SHA256.HashData(content));
}

/// <summary>Operasyonel geçmiş penceresi.</summary>
public static class BootstrapHistoryWindow
{
    /// <summary>
    /// Varsayılan 12 ay. Kabul kriteri 1 "en az bir yıl" istiyor; katalog ve reçete bundan
    /// bağımsız olarak TAM taşınır.
    /// </summary>
    public const int DefaultMonths = 12;
}
