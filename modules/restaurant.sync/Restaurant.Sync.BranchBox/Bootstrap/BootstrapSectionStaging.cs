using Microsoft.Extensions.Options;
using Restaurant.Sync.Dtos;
using Restaurant.Sync.Entities;
using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Security.Cryptography;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using Volo.Abp;
using Volo.Abp.DependencyInjection;
using Volo.Abp.Domain.Repositories;
using Volo.Abp.Uow;

namespace Restaurant.Sync.Bootstrap;

/// <summary>
/// Başlangıç paketinin bölümlerini kutunun diskine indirir ve özetini diskteki dosyalar üzerinden
/// doğrular. Bölüm belleğe alınmaz: bir yıllık sipariş geçmişi bellekte tutulursa tepe bellek sipariş
/// sayısıyla büyür. Özet hiçbir parti yazılmadan önce bütün bölüm için doğrulanır: bozuk bir parti, önceki
/// partiler yazıldıktan sonra fark edilmemeli.
///
/// <para>
/// Yerleşim <c>&lt;StagingDirectory&gt;/&lt;paketId:N&gt;/&lt;bölüm&gt;/&lt;sıra&gt;.chunk</c>; kurulumda kök
/// <c>data/bootstrap</c>'tır, çünkü kutu servisi yalnız <c>data/</c>, <c>identity/</c> ve <c>logs/</c> altına
/// yazabilir (<c>docs/pitfalls.md</c> → kutu çalışma zamanı). Bölüm ve paket adları manifestten, yani tel
/// üzerinden gelir; dizinin dışına çıkan ad reddedilir.
/// </para>
/// </summary>
public class BootstrapSectionStaging : ITransientDependency
{
    private const string ChunkExtension = ".chunk";

    private static readonly Regex SafeSectionName = new("^[A-Za-z0-9_-]{1,128}$", RegexOptions.CultureInvariant);

    private readonly IBootstrapClient _client;
    private readonly IRepository<BootstrapRun, Guid> _runRepository;
    private readonly IUnitOfWorkManager _unitOfWorkManager;

    public BootstrapSectionStaging(
        IBootstrapClient client,
        IRepository<BootstrapRun, Guid> runRepository,
        IUnitOfWorkManager unitOfWorkManager,
        IOptions<BootstrapSyncOptions> options)
    {
        _client = client;
        _runRepository = runRepository;
        _unitOfWorkManager = unitOfWorkManager;

        // Kutu host'u dizini her zaman verir (BranchBoxPaths); boşsa uygulamanın yanındaki data/ kullanılır.
        RootDirectory = Path.GetFullPath(string.IsNullOrWhiteSpace(options.Value.StagingDirectory)
            ? Path.Combine(AppContext.BaseDirectory, "data", "bootstrap")
            : options.Value.StagingDirectory);
    }

    public string RootDirectory { get; }

    /* ========================================
     * İNDİRME ve ÖZET
     * ======================================== */

    /// <summary>
    /// Bölümün eksik chunk'larını indirir ve bölüm özetini doğrular. Kontrol noktasının saydığı ve dosyası
    /// diskte duran chunk yeniden indirilmez; dosyası silinmiş chunk yeniden indirilir. Özet tutmazsa
    /// bölümün dosyaları silinir, indirme ilerlemesi sıfırlanır ve <see cref="SyncErrorCodes.BootstrapHashMismatch"/>
    /// atılır: bir sonraki deneme bölümü baştan indirir.
    /// </summary>
    public async Task DownloadAndVerifyAsync(
        Guid runId,
        Guid packageId,
        BranchBootstrapSectionManifestDto section,
        CancellationToken cancellationToken = default)
    {
        var directory = SectionDirectory(packageId, section.Name);
        Directory.CreateDirectory(directory);

        var downloaded = await GetDownloadedChunkCountAsync(runId, section.Name);

        for (var index = 0; index < section.ChunkCount; index++)
        {
            var path = ChunkPath(directory, index);

            if (index < downloaded && File.Exists(path))
            {
                continue;
            }

            var chunk = await _client.GetChunkAsync(packageId, section.Name, index, cancellationToken);

            // Sırası bozuk veya başka bölüme ait chunk yazılmaz.
            if (chunk.ChunkIndex != index
                || !string.Equals(chunk.SectionName, section.Name, StringComparison.Ordinal)
                || chunk.PackageId != packageId)
            {
                throw new BusinessException(SyncErrorCodes.BootstrapHashMismatch)
                    .WithData("Section", section.Name)
                    .WithData("ExpectedChunkIndex", index)
                    .WithData("ReceivedChunkIndex", chunk.ChunkIndex);
            }

            // Önce geçici dosya, sonra taşıma: yarım yazılmış bir dosya hiçbir zaman chunk adını taşımaz.
            var temporary = path + ".tmp";
            await File.WriteAllBytesAsync(temporary, chunk.Content, cancellationToken);
            File.Move(temporary, path, overwrite: true);

            await RecordChunkDownloadedAsync(runId, section.Name, index);
        }

        if (!string.Equals(await ComputeDigestAsync(directory, section.ChunkCount, cancellationToken), section.Sha256, StringComparison.Ordinal))
        {
            DeleteDirectory(directory);
            await ResetDownloadAsync(runId, section.Name);

            throw new BusinessException(SyncErrorCodes.BootstrapHashMismatch)
                .WithData("Section", section.Name);
        }
    }

    /// <summary>
    /// Doğrulanmış bölümün açılmış içeriği: chunk dosyaları sırayla okunur ve akış olarak açılır.
    /// Bellekte bölümün tamamı değil, okuma tamponları durur.
    /// </summary>
    public Stream OpenContent(Guid packageId, string sectionName, int chunkCount)
    {
        var directory = SectionDirectory(packageId, sectionName);
        var paths = Enumerable.Range(0, chunkCount).Select(i => ChunkPath(directory, i)).ToList();

        return new GZipStream(new ChunkFilesReadStream(paths), CompressionMode.Decompress);
    }

    /* ========================================
     * TEMİZLİK
     * ======================================== */

    /// <summary>Uygulanmış bölümün dosyaları.</summary>
    public void DeleteSection(Guid packageId, string sectionName) =>
        DeleteDirectory(SectionDirectory(packageId, sectionName));

    /// <summary>Koşusu biten paketin bütün dosyaları.</summary>
    public void DeletePackage(Guid packageId) => DeleteDirectory(PackageDirectory(packageId));

    /// <summary>Başka paketlere ait dizinler; koşu başında çağrılır (yarım kalmış eski paketler disk doldurmasın).</summary>
    public void DeleteOtherPackages(Guid packageId)
    {
        if (!Directory.Exists(RootDirectory))
        {
            return;
        }

        var current = packageId.ToString("N");

        foreach (var directory in Directory.EnumerateDirectories(RootDirectory))
        {
            if (!string.Equals(Path.GetFileName(directory), current, StringComparison.OrdinalIgnoreCase))
            {
                DeleteDirectory(directory);
            }
        }
    }

    /* ========================================
     * YOLLAR
     * ======================================== */

    public string PackageDirectory(Guid packageId) => Path.Combine(RootDirectory, packageId.ToString("N"));

    /// <summary>
    /// Bölüm dizini. Ad manifestten gelir: yalnız harf, rakam, alt çizgi ve tire kabul edilir, sonuç yine
    /// de kökün altında olmak zorundadır. Kayıt defterindeki bütün bölüm adları bu kurala uyar.
    /// </summary>
    public string SectionDirectory(Guid packageId, string sectionName)
    {
        if (string.IsNullOrEmpty(sectionName) || !SafeSectionName.IsMatch(sectionName))
        {
            throw new BusinessException(SyncErrorCodes.BootstrapSectionNotClassified)
                .WithData("Section", sectionName ?? string.Empty);
        }

        var directory = Path.GetFullPath(Path.Combine(PackageDirectory(packageId), sectionName));

        if (!directory.StartsWith(RootDirectory + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
        {
            throw new BusinessException(SyncErrorCodes.BootstrapSectionNotClassified)
                .WithData("Section", sectionName);
        }

        return directory;
    }

    private static string ChunkPath(string sectionDirectory, int index) =>
        Path.Combine(sectionDirectory, index.ToString(System.Globalization.CultureInfo.InvariantCulture) + ChunkExtension);

    private static async Task<string> ComputeDigestAsync(string directory, int chunkCount, CancellationToken cancellationToken)
    {
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        var buffer = new byte[81920];

        for (var index = 0; index < chunkCount; index++)
        {
            await using var file = File.OpenRead(ChunkPath(directory, index));
            int read;

            while ((read = await file.ReadAsync(buffer, cancellationToken)) > 0)
            {
                hash.AppendData(buffer, 0, read);
            }
        }

        return Convert.ToBase64String(hash.GetHashAndReset());
    }

    private static void DeleteDirectory(string directory)
    {
        if (Directory.Exists(directory))
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    /* ========================================
     * KONTROL NOKTASI
     * ======================================== */

    private async Task<int> GetDownloadedChunkCountAsync(Guid runId, string sectionName)
    {
        using var uow = _unitOfWorkManager.Begin(requiresNew: true, isTransactional: false);

        var run = await _runRepository.GetAsync(runId);
        var count = run.Checkpoints.FirstOrDefault(x => x.SectionName == sectionName)?.DownloadedChunkCount ?? 0;

        await uow.CompleteAsync();

        return count;
    }

    /// <summary>
    /// İlerleme <b>kendi iş biriminde</b> yazılır: bir sonraki chunk patlarsa, o ana kadar diske yazılmış
    /// chunk'ların ilerlemesi kaybolmamalıdır.
    /// </summary>
    private async Task RecordChunkDownloadedAsync(Guid runId, string sectionName, int chunkIndex)
    {
        using var uow = _unitOfWorkManager.Begin(requiresNew: true, isTransactional: false);

        var run = await _runRepository.GetAsync(runId);
        run.GetOrAddCheckpoint(sectionName).RecordDownloadedChunk(chunkIndex);

        await _runRepository.UpdateAsync(run, autoSave: true);
        await uow.CompleteAsync();
    }

    private async Task ResetDownloadAsync(Guid runId, string sectionName)
    {
        using var uow = _unitOfWorkManager.Begin(requiresNew: true, isTransactional: false);

        var run = await _runRepository.GetAsync(runId);
        run.GetOrAddCheckpoint(sectionName).ResetDownload();

        await _runRepository.UpdateAsync(run, autoSave: true);
        await uow.CompleteAsync();
    }

    /// <summary>Chunk dosyalarını tek bir salt okunur akış gibi sırayla okur.</summary>
    private sealed class ChunkFilesReadStream : Stream
    {
        private readonly IReadOnlyList<string> _paths;
        private int _next;
        private FileStream? _current;

        public ChunkFilesReadStream(IReadOnlyList<string> paths)
        {
            _paths = paths;
        }

        public override bool CanRead => true;
        public override bool CanSeek => false;
        public override bool CanWrite => false;
        public override long Length => throw new NotSupportedException();
        public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }

        public override int Read(byte[] buffer, int offset, int count) => Read(buffer.AsSpan(offset, count));

        public override int Read(Span<byte> buffer)
        {
            while (true)
            {
                if (_current == null)
                {
                    if (_next >= _paths.Count)
                    {
                        return 0;
                    }

                    _current = File.OpenRead(_paths[_next++]);
                }

                var read = _current.Read(buffer);

                if (read > 0)
                {
                    return read;
                }

                _current.Dispose();
                _current = null;
            }
        }

        public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
        {
            while (true)
            {
                if (_current == null)
                {
                    if (_next >= _paths.Count)
                    {
                        return 0;
                    }

                    _current = File.OpenRead(_paths[_next++]);
                }

                var read = await _current.ReadAsync(buffer, cancellationToken);

                if (read > 0)
                {
                    return read;
                }

                await _current.DisposeAsync();
                _current = null;
            }
        }

        public override Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken) =>
            ReadAsync(buffer.AsMemory(offset, count), cancellationToken).AsTask();

        public override void Flush()
        {
        }

        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

        public override void SetLength(long value) => throw new NotSupportedException();

        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                _current?.Dispose();
                _current = null;
            }

            base.Dispose(disposing);
        }
    }
}
