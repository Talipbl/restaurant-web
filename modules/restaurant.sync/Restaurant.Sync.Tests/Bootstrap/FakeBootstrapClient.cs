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
/// bkz. REST-319 - bulut ucunun test ikizi. Motor'un KARAR mantığını sınamak için var:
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
        LastCompletion = null;
        CompletionResult = new BootstrapCompletionResultDto { IsReady = true };
    }

    /// <summary>Bölümü ve manifest satırını kurar; özet gerçek içerikten hesaplanır.</summary>
    public void SetSection(string name, byte[] compressedContent, long recordCount)
    {
        _sections[name] = compressedContent;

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
            ChunkCount = 1
        });
    }

    public Task<BranchBootstrapManifestDto> GetManifestAsync(CancellationToken cancellationToken = default)
    {
        return Task.FromResult(Manifest);
    }

    public Task<BootstrapChunkDto> GetChunkAsync(
        Guid packageId, string sectionName, int chunkIndex, CancellationToken cancellationToken = default)
    {
        ChunkRequestCount++;

        if (FailNextChunkRequest)
        {
            FailNextChunkRequest = false;
            throw new TimeoutException("Ağ kesintisi taklidi.");
        }

        var content = _sections[sectionName];

        if (CorruptContent)
        {
            content = content.ToArray();
            content[^1] ^= 0xFF;
        }

        return Task.FromResult(new BootstrapChunkDto
        {
            PackageId = packageId,
            SectionName = sectionName,
            ChunkIndex = chunkIndex,
            ChunkCount = 1,
            Content = content
        });
    }

    public Task<BootstrapCompletionResultDto> ReportCompletionAsync(
        BootstrapCompletionDto completion, CancellationToken cancellationToken = default)
    {
        LastCompletion = completion;

        return Task.FromResult(CompletionResult);
    }
}
