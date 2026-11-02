using Restaurant.Sync.Bootstrap;
using Restaurant.Sync.Dtos;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Cryptography;
using System.Threading;
using System.Threading.Tasks;
using Volo.Abp.DependencyInjection;

namespace Restaurant.Sync.Tests.Bootstrap;

/// <summary>
/// Bulut ucunun test ikizi. Motor'un KARAR mantığını sınamak için var:
/// neyi reddediyor, nereden devam ediyor, aynı paketi ikinci kez görünce ne yapıyor.
///
/// <para>
/// <b>Singleton:</b> test sınıfı istemciyi yapılandırıp ardından motoru çalıştırıyor; transient
/// olsaydı motor kendi (boş) örneğini alır ve kurulan paket hiç görünmezdi.
/// </para>
/// </summary>
[ExposeServices(typeof(IBootstrapClient), typeof(FakeBootstrapClient))]
public class FakeBootstrapClient : IBootstrapClient, ISingletonDependency
{
    private readonly Dictionary<string, byte[]> _sections = new(StringComparer.Ordinal);

    public BranchBootstrapManifestDto Manifest { get; private set; } = new();

    /// <summary>Kaç kez chunk istendi — "uygulanmış bölüm tekrar indirilmemeli" bunu ölçüyor.</summary>
    public int ChunkRequestCount { get; private set; }

    /// <summary>Bir sonraki chunk isteği patlasın (kesinti taklidi).</summary>
    public bool FailNextChunkRequest { get; set; }

    /// <summary>İçerik bozulmuş olarak dönsün (hash uyuşmazlığı taklidi).</summary>
    public bool CorruptContent { get; set; }

    /// <summary>Bu sayıda chunk isteğinden sonra bütün istekler patlar (bağlantı kopması); null ise kapalı.</summary>
    private int? _failAfterChunkRequests;

    private readonly Dictionary<string, int> _chunkSizes = new(StringComparer.Ordinal);

    /// <summary>Yalnız bu sıradaki chunk bozuk dönsün; null ise kapalı.</summary>
    private int? _corruptChunkIndex;

    /// <summary>Gerçek paketin chunk okuyucusu (paket, bölüm, sıra); null ise elle kurulan bölümler sunulur.</summary>
    private Func<Guid, string, int, Task<byte[]>>? _packageChunks;

    /// <summary>Kutunun gönderdiği son tamamlama raporu; orkestratör testleri bunu okur.</summary>
    public BootstrapCompletionDto? LastCompletion { get; private set; }

    /// <summary>Ready kapısının vereceği cevap; varsayılan "hazır".</summary>
    public BootstrapCompletionResultDto CompletionResult { get; set; } = new() { IsReady = true };

    public void Reset()
    {
        _sections.Clear();
        Manifest = new BranchBootstrapManifestDto();
        ChunkRequestCount = 0;
        FailNextChunkRequest = false;
        CorruptContent = false;
        _failAfterChunkRequests = null;
        _chunkSizes.Clear();
        _corruptChunkIndex = null;
        _packageChunks = null;
        LastCompletion = null;
        CompletionResult = new BootstrapCompletionResultDto { IsReady = true };
    }

    /// <summary>
    /// Bölümü ve manifest satırını kurar; özet gerçek içerikten hesaplanır. <paramref name="chunkSize"/>
    /// verilirse içerik o boyutta chunk'lara bölünür (bulutun 4 MB'lık bölmesinin küçük karşılığı).
    /// </summary>
    public void SetSection(string name, byte[] compressedContent, long recordCount, int? chunkSize = null)
    {
        _sections[name] = compressedContent;

        var size = chunkSize ?? Math.Max(compressedContent.Length, 1);
        _chunkSizes[name] = size;
        var chunkCount = Math.Max(1, (compressedContent.Length + size - 1) / size);

        Manifest.Sections.RemoveAll(x => x.Name == name);
        Manifest.Sections.Add(new BranchBootstrapSectionManifestDto
        {
            Name = name,
            Sequence = 10,
            AtomicGroup = 1,
            IsRequired = true,
            RecordCount = recordCount,
            ByteSize = compressedContent.Length,
            Sha256 = Convert.ToBase64String(SHA256.HashData(compressedContent)),
            ChunkCount = chunkCount
        });
    }

    /// <summary>
    /// <paramref name="successfulRequests"/> chunk isteğinden sonra bütün chunk istekleri patlar:
    /// bulut bağlantısının kopup <see cref="RestoreConnection"/> çağrılana kadar dönmemesi.
    /// </summary>
    public void FailAfterChunkRequests(int successfulRequests) => _failAfterChunkRequests = ChunkRequestCount + successfulRequests;

    public void RestoreConnection() => _failAfterChunkRequests = null;

    /// <summary>
    /// Yalnız <paramref name="chunkIndex"/> sıradaki chunk bozuk döner: önceki chunk'lar sağlamdır, yani
    /// içerik akış olarak okunsaydı ilk partiler yazılabilirdi.
    /// </summary>
    public void CorruptChunk(int chunkIndex) => _corruptChunkIndex = chunkIndex;

    /// <summary>
    /// Bulutun ürettiği gerçek paketi sunar: manifest bulutun eşlemesinden, chunk'lar paket deposundan
    /// okunur. Uçtan uca testte kutu bulutun yazdığı baytları uygular; kesinti taklitleri yine çalışır.
    /// </summary>
    public void ServePackage(BranchBootstrapManifestDto manifest, Func<Guid, string, int, Task<byte[]>> readChunk)
    {
        _sections.Clear();
        _chunkSizes.Clear();
        Manifest = manifest;
        _packageChunks = readChunk;
    }

    public Task<BranchBootstrapManifestDto> GetManifestAsync(CancellationToken cancellationToken = default)
    {
        return Task.FromResult(Manifest);
    }

    public async Task<BootstrapChunkDto> GetChunkAsync(
        Guid packageId, string sectionName, int chunkIndex, CancellationToken cancellationToken = default)
    {
        ChunkRequestCount++;

        if (FailNextChunkRequest)
        {
            FailNextChunkRequest = false;
            throw new TimeoutException("Ağ kesintisi taklidi.");
        }

        if (_failAfterChunkRequests is { } limit && ChunkRequestCount > limit)
        {
            throw new System.Net.Http.HttpRequestException("Bulut bağlantısı kopması taklidi.");
        }

        if (_packageChunks != null)
        {
            return new BootstrapChunkDto
            {
                PackageId = packageId,
                SectionName = sectionName,
                ChunkIndex = chunkIndex,
                ChunkCount = Manifest.Sections.Single(x => x.Name == sectionName).ChunkCount,
                Content = await _packageChunks(packageId, sectionName, chunkIndex)
            };
        }

        var whole = _sections[sectionName];
        var chunkSize = _chunkSizes.TryGetValue(sectionName, out var configuredSize) ? configuredSize : Math.Max(whole.Length, 1);
        var chunkCount = Math.Max(1, (whole.Length + chunkSize - 1) / chunkSize);
        var offset = Math.Min(chunkIndex * chunkSize, whole.Length);
        var content = whole.Skip(offset).Take(chunkSize).ToArray();

        if (CorruptContent || _corruptChunkIndex == chunkIndex)
        {
            content = content.ToArray();
            content[^1] ^= 0xFF;
        }

        return new BootstrapChunkDto
        {
            PackageId = packageId,
            SectionName = sectionName,
            ChunkIndex = chunkIndex,
            ChunkCount = chunkCount,
            Content = content
        };
    }

    public Task<BootstrapCompletionResultDto> ReportCompletionAsync(
        BootstrapCompletionDto completion, CancellationToken cancellationToken = default)
    {
        LastCompletion = completion;

        return Task.FromResult(CompletionResult);
    }
}
