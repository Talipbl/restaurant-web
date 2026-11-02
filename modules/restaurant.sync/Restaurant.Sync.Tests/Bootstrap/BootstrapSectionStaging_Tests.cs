using Restaurant.Sync.Bootstrap;
using Restaurant.Sync.Dtos;
using Restaurant.Sync.Entities;
using Shouldly;
using System;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net.Http;
using System.Threading.Tasks;
using Volo.Abp;
using Volo.Abp.Domain.Repositories;
using Xunit;

namespace Restaurant.Sync.Tests.Bootstrap;

/// <summary>
/// Paket bölümünün diske indirilmesi ve özetinin diskteki dosyalar üzerinden doğrulanması.
///
/// <para>
/// Kesintide indirme kaldığı chunk'tan sürer; özeti tutmayan bölüm baştan indirilir. Bölüm ve paket adları
/// manifestten geldiği için dosyalar aktarım dizininin dışına yazılamaz.
/// </para>
/// </summary>
public class BootstrapSectionStaging_Tests : SyncIntegrationTestBase
{
    private const string Section = "Orders";
    private const int ChunkSize = 3000;

    private readonly FakeBootstrapClient _client;
    private readonly BootstrapSectionStaging _staging;
    private readonly IRepository<BootstrapRun, Guid> _runs;

    private readonly Guid _packageId = Guid.NewGuid();
    private readonly byte[] _raw;
    private Guid _runId;

    public BootstrapSectionStaging_Tests()
    {
        _client = GetRequiredService<FakeBootstrapClient>();
        _staging = GetRequiredService<BootstrapSectionStaging>();
        _runs = GetRequiredService<IRepository<BootstrapRun, Guid>>();

        // Rastgele bayt sıkışmaz: sıkıştırılmış içerik 3.000 baytlık dört chunk'a bölünür.
        _raw = new byte[10_000];
        new Random(323).NextBytes(_raw);

        _client.Reset();
        _client.SetSection(Section, Compress(_raw), recordCount: 1, chunkSize: ChunkSize);
    }

    private BranchBootstrapSectionManifestDto Manifest => _client.Manifest.Sections.Single(x => x.Name == Section);

    [Fact]
    public async Task Should_Store_Every_Chunk_Under_Package_And_Section_Directory_And_Open_The_Original_Content()
    {
        await CreateRunAsync();

        await _staging.DownloadAndVerifyAsync(_runId, _packageId, Manifest);

        Manifest.ChunkCount.ShouldBe(4);
        var directory = Path.Combine(_staging.RootDirectory, _packageId.ToString("N"), Section);
        Directory.GetFiles(directory).Select(Path.GetFileName).OrderBy(x => x)
            .ShouldBe(new[] { "0.chunk", "1.chunk", "2.chunk", "3.chunk" });

        (await ReadContentAsync()).ShouldBe(_raw);
        (await DownloadedChunkCountAsync()).ShouldBe(4);
    }

    [Fact]
    public async Task Should_Continue_Half_Download_From_The_Next_Chunk_When_Connection_Returns()
    {
        await CreateRunAsync();
        _client.FailAfterChunkRequests(2);

        await Should.ThrowAsync<HttpRequestException>(() => _staging.DownloadAndVerifyAsync(_runId, _packageId, Manifest));
        (await DownloadedChunkCountAsync()).ShouldBe(2);

        _client.RestoreConnection();
        var before = _client.ChunkRequestCount;

        await _staging.DownloadAndVerifyAsync(_runId, _packageId, Manifest);

        (_client.ChunkRequestCount - before).ShouldBe(2);
        (await ReadContentAsync()).ShouldBe(_raw);
    }

    [Fact]
    public async Task Should_Request_No_Chunk_When_Section_Is_Already_On_Disk()
    {
        await CreateRunAsync();
        await _staging.DownloadAndVerifyAsync(_runId, _packageId, Manifest);
        var before = _client.ChunkRequestCount;

        await _staging.DownloadAndVerifyAsync(_runId, _packageId, Manifest);

        _client.ChunkRequestCount.ShouldBe(before);
    }

    [Fact]
    public async Task Should_Download_Again_The_Chunk_Whose_File_Was_Deleted()
    {
        await CreateRunAsync();
        await _staging.DownloadAndVerifyAsync(_runId, _packageId, Manifest);
        File.Delete(Path.Combine(_staging.SectionDirectory(_packageId, Section), "1.chunk"));
        var before = _client.ChunkRequestCount;

        await _staging.DownloadAndVerifyAsync(_runId, _packageId, Manifest);

        (_client.ChunkRequestCount - before).ShouldBe(1);
        (await ReadContentAsync()).ShouldBe(_raw);
    }

    [Fact]
    public async Task Should_Reset_Download_And_Fail_When_Digest_Does_Not_Match()
    {
        await CreateRunAsync();
        _client.CorruptContent = true;

        var exception = await Should.ThrowAsync<BusinessException>(() => _staging.DownloadAndVerifyAsync(_runId, _packageId, Manifest));

        exception.Code.ShouldBe(SyncErrorCodes.BootstrapHashMismatch);
        (await DownloadedChunkCountAsync()).ShouldBe(0);
        Directory.Exists(_staging.SectionDirectory(_packageId, Section)).ShouldBeFalse();

        // Bulut doğru içeriği verince bölüm baştan indirilir ve doğrulanır.
        _client.CorruptContent = false;
        var before = _client.ChunkRequestCount;

        await _staging.DownloadAndVerifyAsync(_runId, _packageId, Manifest);

        (_client.ChunkRequestCount - before).ShouldBe(4);
        (await ReadContentAsync()).ShouldBe(_raw);
    }

    [Theory]
    [InlineData("..")]
    [InlineData("../disari")]
    [InlineData("..\\disari")]
    [InlineData("Orders/../../disari")]
    [InlineData("C:\\disari")]
    [InlineData("")]
    public async Task Should_Write_Nothing_Outside_Staging_Directory_When_Section_Name_Escapes_It(string sectionName)
    {
        await CreateRunAsync();
        var parent = Directory.GetParent(_staging.RootDirectory)!.FullName;
        var section = new BranchBootstrapSectionManifestDto { Name = sectionName, ChunkCount = 1, Sha256 = Manifest.Sha256 };

        var exception = await Should.ThrowAsync<BusinessException>(() => _staging.DownloadAndVerifyAsync(_runId, _packageId, section));

        exception.Code.ShouldBe(SyncErrorCodes.BootstrapSectionNotClassified);
        _client.ChunkRequestCount.ShouldBe(0);
        Directory.Exists(Path.Combine(parent, "disari")).ShouldBeFalse();
        Directory.Exists(@"C:\disari").ShouldBeFalse();
    }

    [Fact]
    public async Task Should_Delete_Directories_Of_Other_Packages_And_Keep_The_Current_One()
    {
        await CreateRunAsync();
        await _staging.DownloadAndVerifyAsync(_runId, _packageId, Manifest);

        var other = _staging.PackageDirectory(Guid.NewGuid());
        Directory.CreateDirectory(Path.Combine(other, Section));
        await File.WriteAllBytesAsync(Path.Combine(other, Section, "0.chunk"), new byte[] { 1, 2, 3 });

        _staging.DeleteOtherPackages(_packageId);

        Directory.Exists(other).ShouldBeFalse();
        (await ReadContentAsync()).ShouldBe(_raw);
    }

    [Fact]
    public async Task Should_Delete_Section_And_Package_Directories()
    {
        await CreateRunAsync();
        await _staging.DownloadAndVerifyAsync(_runId, _packageId, Manifest);

        _staging.DeleteSection(_packageId, Section);
        Directory.Exists(_staging.SectionDirectory(_packageId, Section)).ShouldBeFalse();
        Directory.Exists(_staging.PackageDirectory(_packageId)).ShouldBeTrue();

        _staging.DeletePackage(_packageId);
        Directory.Exists(_staging.PackageDirectory(_packageId)).ShouldBeFalse();
    }

    /* ========================================
     * YARDIMCILAR
     * ======================================== */

    private async Task CreateRunAsync()
    {
        _runId = Guid.NewGuid();

        await WithUnitOfWorkAsync(() => _runs.InsertAsync(
            new BootstrapRun(_runId, _packageId, Guid.NewGuid(), SyncTestData.BranchId, BootstrapProtocol.Version, "test", DateTime.UtcNow),
            autoSave: true));
    }

    private async Task<int> DownloadedChunkCountAsync()
    {
        var count = -1;

        await WithUnitOfWorkAsync(async () =>
        {
            var run = await _runs.GetAsync(_runId);
            count = run.Checkpoints.SingleOrDefault(x => x.SectionName == Section)?.DownloadedChunkCount ?? 0;
        });

        return count;
    }

    private async Task<byte[]> ReadContentAsync()
    {
        await using var content = _staging.OpenContent(_packageId, Section, Manifest.ChunkCount);
        using var output = new MemoryStream();
        await content.CopyToAsync(output);

        return output.ToArray();
    }

    private static byte[] Compress(byte[] raw)
    {
        using var output = new MemoryStream();

        using (var gzip = new GZipStream(output, CompressionLevel.Optimal, leaveOpen: true))
        {
            gzip.Write(raw);
        }

        return output.ToArray();
    }
}
