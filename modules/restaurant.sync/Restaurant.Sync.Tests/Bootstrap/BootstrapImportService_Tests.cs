using Microsoft.Extensions.Localization;
using Restaurant.Devices.Entities;
using Restaurant.Order.Entities;
using Restaurant.Sync.Bootstrap;
using Restaurant.Sync.Bootstrap.Payloads;
using Restaurant.Sync.Dtos;
using Restaurant.Sync.Entities;
using Restaurant.Sync.Localization;
using Shouldly;
using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;
using Volo.Abp;
using Volo.Abp.Domain.Repositories;
using Volo.Abp.Localization;
using Xunit;

namespace Restaurant.Sync.Tests.Bootstrap;

/// <summary>
/// Kutu tarafı import motoru: sözleşme doğrulaması, özet kontrolü, izin listesi,
/// dayanıklılık ve tekrar teslim.
///
/// <para>
/// Bulut ucu taklit ediliyor (<see cref="FakeBootstrapClient"/>): sınanan şey motorun KARAR
/// mantığı — neyi reddediyor, nereden devam ediyor, aynı paketi ikinci kez görünce ne yapıyor.
/// </para>
/// </summary>
public class BootstrapImportService_Tests : SyncIntegrationTestBase
{
    private readonly FakeBootstrapClient _client;
    private readonly BootstrapImportService _service;
    private readonly IRepository<BootstrapRun, Guid> _runRepository;
    private readonly IRepository<OrderSequence, Guid> _sequenceRepository;

    private readonly Guid _boxId = Guid.NewGuid();
    private readonly Guid _ouId = Guid.NewGuid();

    public BootstrapImportService_Tests()
    {
        _client = GetRequiredService<FakeBootstrapClient>();
        _service = GetRequiredService<BootstrapImportService>();
        _runRepository = GetRequiredService<IRepository<BootstrapRun, Guid>>();
        _sequenceRepository = GetRequiredService<IRepository<OrderSequence, Guid>>();

        _client.Reset();
    }

    /* ========================================
     * MUTLU YOL ve KİMLİK KORUNUMU
     * ======================================== */

    [Fact]
    public async Task Import_should_apply_sections_and_complete_the_run()
    {
        await SeedSequencesAsync(NewSequence(), NewSequence());

        BootstrapRun run = null!;
        await WithUnitOfWorkAsync(async () => run = await _service.RunAsync(_boxId, null, _ouId));

        run.Status.ShouldBe(BootstrapRunStatus.Completed);

        await WithUnitOfWorkAsync(async () =>
        {
            (await _sequenceRepository.GetListAsync(x => x.OrganizationUnitId == _ouId)).Count.ShouldBe(2);

            var stored = await _runRepository.GetAsync(run.Id);
            stored.IsSectionApplied("OrderSequences").ShouldBeTrue();
            stored.Checkpoints.Single(x => x.SectionName == "OrderSequences").AppliedRecordCount.ShouldBe(2);
        });
    }

    /// <summary>
    /// Koşu, paketin kapsadığı son anı saklar. Manifest diskteki chunk'larla
    /// birlikte silinebildiği için bu bilgi başka hiçbir yerde kalıcı değil; bulut da kutunun
    /// "hangi ana kadar olan veriye sahip" olduğunu heartbeat'te buradan öğrenir.
    /// </summary>
    [Fact]
    public async Task Import_should_persist_the_final_watermark_on_the_run()
    {
        await SeedSequencesAsync(NewSequence());

        var watermark = new DateTime(2026, 9, 10, 5, 55, 0, DateTimeKind.Utc);
        _client.Manifest.FinalWatermark = watermark;

        BootstrapRun run = null!;
        await WithUnitOfWorkAsync(async () => run = await _service.RunAsync(_boxId, null, _ouId));

        await WithUnitOfWorkAsync(async () =>
            (await _runRepository.GetAsync(run.Id)).FinalWatermark.ShouldBe(watermark));
    }

    [Fact]
    public async Task Import_should_preserve_primary_keys()
    {
        var sequence = NewSequence();
        await SeedSequencesAsync(sequence);

        await WithUnitOfWorkAsync(() => _service.RunAsync(_boxId, null, _ouId));

        await WithUnitOfWorkAsync(async () =>
            (await _sequenceRepository.FindAsync(sequence.Id)).ShouldNotBeNull());
    }

    /// <summary>
    /// Sayaç DEĞERİYLE gelmeli. <c>LastNumber</c> private setter'lıdır; CLR property serileştirmesi
    /// onu 0'lar ve kutu buluttaki numaralarla çakışan numara üretirdi.
    /// </summary>
    [Fact]
    public async Task Import_should_preserve_the_order_number_counter()
    {
        var sequence = NewSequence();
        sequence.GetNext();
        sequence.GetNext();
        sequence.GetNext();
        await SeedSequencesAsync(sequence);

        await WithUnitOfWorkAsync(() => _service.RunAsync(_boxId, null, _ouId));

        await WithUnitOfWorkAsync(async () =>
            (await _sequenceRepository.GetAsync(sequence.Id)).LastNumber.ShouldBe(3));
    }

    /* ========================================
     * SÖZLEŞME ve KAPSAM
     * ======================================== */

    /// <summary>Kabul kriteri 8: uyumsuz protokolde yerel veri DEĞİŞMEDEN işlem durur.</summary>
    [Fact]
    public async Task Incompatible_protocol_should_stop_before_touching_local_data()
    {
        await SeedSequencesAsync(NewSequence());
        _client.Manifest.ProtocolVersion = BootstrapProtocol.Version + 1;

        await WithUnitOfWorkAsync(async () =>
            (await Should.ThrowAsync<BusinessException>(() => _service.RunAsync(_boxId, null, _ouId)))
                .Code.ShouldBe(SyncErrorCodes.BootstrapProtocolMismatch));

        await WithUnitOfWorkAsync(async () =>
        {
            (await _sequenceRepository.GetListAsync(x => x.OrganizationUnitId == _ouId)).ShouldBeEmpty();
            (await _runRepository.GetListAsync()).ShouldBeEmpty();
        });
    }

    /// <summary>
    /// Taşıma biçimi değişmeden protokol sürümü artan paket, okuyucu sürümünü bilen kutuya
    /// kabul ettirilir. Sürümü bilinmeyen alanla (0) gelen paket için eşitlik kuralı yukarıdaki testte durur.
    /// </summary>
    [Fact]
    public async Task Okuyucu_surumu_uyan_yeni_protokollu_paket_kabul_edilir()
    {
        await SeedSequencesAsync(NewSequence());
        _client.Manifest.ProtocolVersion = BootstrapProtocol.Version + 1;
        _client.Manifest.MinReaderProtocolVersion = BootstrapProtocol.Version;

        BootstrapRun run = null!;
        await WithUnitOfWorkAsync(async () => run = await _service.RunAsync(_boxId, null, _ouId));

        run.Status.ShouldBe(BootstrapRunStatus.Completed);
    }

    [Fact]
    public async Task Okuyucu_surumu_kutudan_yuksek_paket_reddedilir_ve_yerel_veri_degismez()
    {
        await SeedSequencesAsync(NewSequence());
        _client.Manifest.ProtocolVersion = BootstrapProtocol.Version + 1;
        _client.Manifest.MinReaderProtocolVersion = BootstrapProtocol.Version + 1;

        await WithUnitOfWorkAsync(async () =>
            (await Should.ThrowAsync<BusinessException>(() => _service.RunAsync(_boxId, null, _ouId)))
                .Code.ShouldBe(SyncErrorCodes.BootstrapProtocolMismatch));

        await WithUnitOfWorkAsync(async () =>
            (await _sequenceRepository.GetListAsync(x => x.OrganizationUnitId == _ouId)).ShouldBeEmpty());
    }

    /// <summary>
    /// Kutunun taşıma biçiminden eski paket, okuyucu sürümü kutuya uysa da reddedilir.
    /// </summary>
    [Fact]
    public async Task Kutunun_tasima_biciminden_eski_paket_reddedilir_ve_yerel_veri_degismez()
    {
        await SeedSequencesAsync(NewSequence());
        _client.Manifest.ProtocolVersion = BootstrapProtocol.MinReaderVersion - 1;
        _client.Manifest.MinReaderProtocolVersion = BootstrapProtocol.MinReaderVersion;

        await WithUnitOfWorkAsync(async () =>
            (await Should.ThrowAsync<BusinessException>(() => _service.RunAsync(_boxId, null, _ouId)))
                .Code.ShouldBe(SyncErrorCodes.BootstrapProtocolMismatch));

        await WithUnitOfWorkAsync(async () =>
            (await _sequenceRepository.GetListAsync(x => x.OrganizationUnitId == _ouId)).ShouldBeEmpty());
    }

    /// <summary>
    /// Şema sürümü kontrolü eşitlik olarak kalır: fark varsa paket başlamadan reddedilir ve
    /// hata metni kutu yazılımının güncellenmesini ister.
    /// </summary>
    [Theory]
    [InlineData("tr", "güncelleyin")]
    [InlineData("en", "update the box software")]
    [InlineData("ru", "обновите")]
    public async Task Sema_surumu_farkli_paket_reddedilir_ve_guncelleme_ister(string culture, string expectedText)
    {
        await SeedSequencesAsync(NewSequence());
        _client.Manifest.SchemaVersion = "20991231000000_BaskaSema";

        await WithUnitOfWorkAsync(async () =>
            (await Should.ThrowAsync<BusinessException>(() => _service.RunAsync(_boxId, null, _ouId)))
                .Code.ShouldBe(SyncErrorCodes.BootstrapSchemaMismatch));

        await WithUnitOfWorkAsync(async () =>
            (await _sequenceRepository.GetListAsync(x => x.OrganizationUnitId == _ouId)).ShouldBeEmpty());

        using (CultureHelper.Use(culture))
        {
            var localizer = GetRequiredService<IStringLocalizer<SyncResource>>();

            localizer[SyncErrorCodes.BootstrapSchemaMismatch].Value.ShouldContain(expectedText);
            localizer[SyncErrorCodes.ProtocolBoxOutdated].Value.ShouldContain(expectedText);
        }
    }

    [Theory]
    [InlineData(true, false)]
    [InlineData(false, true)]
    public async Task Package_for_another_box_or_branch_must_be_rejected(bool wrongBox, bool wrongBranch)
    {
        await SeedSequencesAsync(NewSequence());

        if (wrongBox) _client.Manifest.BranchBoxId = Guid.NewGuid();
        if (wrongBranch) _client.Manifest.OrganizationUnitId = Guid.NewGuid();

        await WithUnitOfWorkAsync(async () =>
            (await Should.ThrowAsync<BusinessException>(() => _service.RunAsync(_boxId, null, _ouId)))
                .Code.ShouldBe(SyncErrorCodes.BootstrapPackageScopeMismatch));
    }

    /// <summary>
    /// İkinci savunma hattı: manifest doğru şubeyi söylese bile İÇERİKTE başka şubenin satırı
    /// varsa kutu yazmaz. <c>OrderSequence</c>'ta şube arayüzü yok — kontrol sütuna bakıyor.
    /// </summary>
    [Fact]
    public async Task Row_for_another_branch_must_be_rejected_on_the_box()
    {
        var foreign = new OrderSequence(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), DateTime.UtcNow.Date);
        await SeedSequencesAsync(foreign);

        await WithUnitOfWorkAsync(async () =>
            (await Should.ThrowAsync<BusinessException>(() => _service.RunAsync(_boxId, null, _ouId)))
                .Code.ShouldBe(SyncErrorCodes.BootstrapPackageScopeMismatch));

        await WithUnitOfWorkAsync(async () =>
            (await _sequenceRepository.FindAsync(foreign.Id)).ShouldBeNull());
    }

    /// <summary>
    /// İzin listesi: bulut yanlışlıkla dışlanmış bir tip (burada kutu kaydı ve kimlik hash'i)
    /// gönderse bile kutu onu yazmaz. Kapsam kayıt defteri kutu tarafında da zorlanıyor.
    /// </summary>
    [Fact]
    public async Task Excluded_type_in_content_must_be_rejected()
    {
        var leakedBox = new BranchBox(Guid.NewGuid(), _ouId, "Sızan kutu kaydı");
        await SeedContentAsync(1, leakedBox);

        await WithUnitOfWorkAsync(async () =>
            (await Should.ThrowAsync<BusinessException>(() => _service.RunAsync(_boxId, null, _ouId)))
                .Code.ShouldBe(SyncErrorCodes.BootstrapSectionNotClassified));

        await WithUnitOfWorkAsync(async () =>
            (await GetRequiredService<IRepository<BranchBox, Guid>>().FindAsync(leakedBox.Id)).ShouldBeNull());
    }

    /// <summary>
    /// Sürekli tanım kanalı kutunun tanımadığı kayıt türünü atlar; başlangıç paketi ise reddeder:
    /// ilk kurulumda atlanan bir tür sessizce eksik veriyle Ready demek olurdu.
    /// </summary>
    [Fact]
    public async Task Bilinmeyen_kayit_turu_baslangic_paketinde_reddedilir()
    {
        var content = new BootstrapSectionContent();
        content.Entities["Restaurant.Gelecek.YeniKayitTuru"] = new List<BootstrapRow>
        {
            new() { Values = { ["Id"] = JsonSerializer.SerializeToElement(Guid.NewGuid()) } }
        };
        _client.SetSection("OrderSequences", Compress(JsonSerializer.SerializeToUtf8Bytes(content, BootstrapJson.Options)), 1);
        _client.Manifest.PackageId = Guid.NewGuid();
        _client.Manifest.BranchBoxId = _boxId;
        _client.Manifest.OrganizationUnitId = _ouId;
        _client.Manifest.TenantId = null;
        _client.Manifest.ProtocolVersion = BootstrapProtocol.Version;
        _client.Manifest.SchemaVersion = BootstrapSchemaVersion.Unknown;

        await WithUnitOfWorkAsync(async () =>
            (await Should.ThrowAsync<BusinessException>(() => _service.RunAsync(_boxId, null, _ouId)))
                .Code.ShouldBe(SyncErrorCodes.BootstrapSectionNotClassified));
    }

    /// <summary>Kabul kriteri 7: bozuk/değiştirilmiş içerik hash uyuşmazlığı nedeniyle uygulanmaz.</summary>
    [Fact]
    public async Task Corrupted_content_must_not_be_applied()
    {
        await SeedSequencesAsync(NewSequence());
        _client.CorruptContent = true;

        await WithUnitOfWorkAsync(async () =>
            (await Should.ThrowAsync<BusinessException>(() => _service.RunAsync(_boxId, null, _ouId)))
                .Code.ShouldBe(SyncErrorCodes.BootstrapHashMismatch));

        await WithUnitOfWorkAsync(async () =>
            (await _sequenceRepository.GetListAsync(x => x.OrganizationUnitId == _ouId)).ShouldBeEmpty());
    }

    /// <summary>
    /// Sayı tutmazsa bölüm uygulanmış SAYILMAZ. Grubun geri alındığı burada
    /// doğrulanamaz: test host'u transaction'ı kapatıyor (bkz. CLAUDE.md → UoW tuzağı).
    /// </summary>
    [Fact]
    public async Task Record_count_mismatch_should_fail_the_run_without_marking_the_section_applied()
    {
        await SeedSequencesAsync(NewSequence(), NewSequence());
        _client.Manifest.Sections.Single(x => x.Name == "OrderSequences").RecordCount = 99;

        await WithUnitOfWorkAsync(async () =>
            (await Should.ThrowAsync<BusinessException>(() => _service.RunAsync(_boxId, null, _ouId)))
                .Code.ShouldBe(SyncErrorCodes.BootstrapRecordCountMismatch));

        await WithUnitOfWorkAsync(async () =>
        {
            var run = (await _runRepository.GetListAsync()).Single();

            run.Status.ShouldBe(BootstrapRunStatus.Failed);
            run.IsSectionApplied("OrderSequences").ShouldBeFalse();
        });
    }

    /* ========================================
     * DAYANIKLILIK ve TEKRAR
     * ======================================== */

    [Fact]
    public async Task Reapplying_the_same_package_must_not_duplicate_data()
    {
        await SeedSequencesAsync(NewSequence(), NewSequence());

        Guid firstRunId = default;
        await WithUnitOfWorkAsync(async () => firstRunId = (await _service.RunAsync(_boxId, null, _ouId)).Id);

        Guid secondRunId = default;
        await WithUnitOfWorkAsync(async () => secondRunId = (await _service.RunAsync(_boxId, null, _ouId)).Id);

        secondRunId.ShouldBe(firstRunId, "aynı paket için ikinci koşu açılmamalı");

        await WithUnitOfWorkAsync(async () =>
        {
            (await _sequenceRepository.GetListAsync(x => x.OrganizationUnitId == _ouId)).Count.ShouldBe(2);
            (await _runRepository.GetListAsync()).Count.ShouldBe(1);
        });

        _client.ChunkRequestCount.ShouldBe(1);
    }

    [Fact]
    public async Task Interrupted_run_should_resume_and_complete()
    {
        await SeedSequencesAsync(NewSequence(), NewSequence());
        _client.FailNextChunkRequest = true;

        await WithUnitOfWorkAsync(async () =>
            await Should.ThrowAsync<Exception>(() => _service.RunAsync(_boxId, null, _ouId)));

        await WithUnitOfWorkAsync(async () =>
            (await _runRepository.GetListAsync()).Single().Status.ShouldBe(BootstrapRunStatus.Failed));

        BootstrapRun resumed = null!;
        await WithUnitOfWorkAsync(async () => resumed = await _service.RunAsync(_boxId, null, _ouId));

        resumed.Status.ShouldBe(BootstrapRunStatus.Completed);

        await WithUnitOfWorkAsync(async () =>
        {
            (await _sequenceRepository.GetListAsync(x => x.OrganizationUnitId == _ouId)).Count.ShouldBe(2);
            (await _runRepository.GetListAsync()).Count.ShouldBe(1);
        });
    }

    /* ========================================
     * PAKET KURULUMU
     * ======================================== */

    private OrderSequence NewSequence() =>
        new(Guid.NewGuid(), _ouId, Guid.NewGuid(), DateTime.UtcNow.Date);

    private Task SeedSequencesAsync(params OrderSequence[] sequences) =>
        SeedContentAsync(sequences.Length, sequences.Cast<object>().ToArray());

    /// <summary>
    /// "OrderSequences" bölümünü, verilen entity'lerin gerçek satır serileştirmesiyle kurar.
    /// Entity'ler veritabanına YAZILMAZ; yalnız EF entry'si üzerinden satıra çevrilir.
    /// </summary>
    private async Task SeedContentAsync(long recordCount, params object[] entities)
    {
        var content = new BootstrapSectionContent();

        await WithUnitOfWorkAsync(async () =>
        {
            foreach (var group in entities.GroupBy(e => e.GetType()))
            {
                var dbContext = await BootstrapDbContextResolver.GetDbContextAsync(ServiceProvider, group.Key);

                content.Entities[group.Key.FullName!] = group
                    .Select(e => BootstrapRowSerializer.ToRow(dbContext.Entry(e)))
                    .ToList();
            }
        });

        _client.SetSection("OrderSequences", Compress(JsonSerializer.SerializeToUtf8Bytes(content, BootstrapJson.Options)), recordCount);
        _client.Manifest.PackageId = Guid.NewGuid();
        _client.Manifest.BranchBoxId = _boxId;
        _client.Manifest.OrganizationUnitId = _ouId;
        _client.Manifest.TenantId = null;
        _client.Manifest.ProtocolVersion = BootstrapProtocol.Version;
        _client.Manifest.SchemaVersion = BootstrapSchemaVersion.Unknown;
    }

    private static byte[] Compress(byte[] content)
    {
        using var output = new MemoryStream();
        using (var gzip = new GZipStream(output, CompressionLevel.Optimal, leaveOpen: true))
        {
            gzip.Write(content, 0, content.Length);
        }

        return output.ToArray();
    }
}
