using Restaurant.Order.Entities;
using Restaurant.Sync.Bootstrap;
using Restaurant.Sync.Bootstrap.Payloads;
using Restaurant.Sync.Dtos;
using Shouldly;
using System;
using System.Linq;
using System.Threading.Tasks;
using Volo.Abp;
using Volo.Abp.Domain.Repositories;
using Xunit;

namespace Restaurant.Sync.Tests.Bootstrap;

/// <summary>
/// Kutunun aktarımı baştan sona yürütmesi.
///
/// <para>
/// Sınanan şey sıralama ve raporlama: kimlik kanalı SONUNA kadar koşuyor mu, paket uygulanıyor
/// mu, kutu ne uyguladığını doğru bildiriyor mu ve bulutun kararına uyuyor mu. "Hazır" kararının
/// kendisi burada değil, Ready kapısında sınanıyor (<c>BootstrapReadyGate_Tests</c>).
/// </para>
/// </summary>
public class BootstrapOrchestrator_Tests : SyncIntegrationTestBase
{
    private readonly FakeBootstrapClient _client;
    private readonly FakeBranchBoxIdentityStore _identityStore;
    private readonly FakeIdentitySyncClient _identityClient;
    private readonly FakeCatalogSyncClient _catalogClient;
    private readonly BootstrapOrchestrator _orchestrator;
    private readonly IRepository<OrderSequence, Guid> _sequenceRepository;

    private readonly Guid _boxId = Guid.NewGuid();
    private readonly Guid _ouId = SyncTestData.BranchId;

    public BootstrapOrchestrator_Tests()
    {
        _client = GetRequiredService<FakeBootstrapClient>();
        _identityStore = GetRequiredService<FakeBranchBoxIdentityStore>();
        _identityClient = GetRequiredService<FakeIdentitySyncClient>();
        _catalogClient = GetRequiredService<FakeCatalogSyncClient>();
        _orchestrator = GetRequiredService<BootstrapOrchestrator>();
        _sequenceRepository = GetRequiredService<IRepository<OrderSequence, Guid>>();

        _client.Reset();
        _identityStore.Reset();
        _identityClient.Reset();
        _catalogClient.Reset();
        _identityStore.Provision(_boxId, _ouId);
    }

    /* ========================================
     * MUTLU YOL
     * ======================================== */

    [Fact]
    public async Task Orchestrator_should_apply_the_package_and_report_what_it_applied()
    {
        await SeedPackageAsync(NewSequence(), NewSequence());

        var result = await RunAsync();

        result.Status.ShouldBe(BootstrapOrchestrationStatus.Ready);

        var completion = _client.LastCompletion.ShouldNotBeNull();
        completion.PackageId.ShouldBe(_client.Manifest.PackageId);
        completion.IsIdentityComplete.ShouldBeTrue();
        completion.IsCatalogComplete.ShouldBeTrue();
        completion.Sections.Single().Name.ShouldBe("OrderSequences");
        completion.Sections.Single().AppliedRecordCount.ShouldBe(2);

        await WithUnitOfWorkAsync(async () =>
            (await _sequenceRepository.GetListAsync(x => x.OrganizationUnitId == _ouId)).Count.ShouldBe(2));
    }

    /* ========================================
     * KİMLİK KANALI ÖNCE BİTER
     * ======================================== */

    /// <summary>
    /// Kimlik pakete girmez. Başarılı bir kimlik turu BİTMİŞ bir snapshot demek
    /// değildir: tur sayfa sınırına takılmış olabilir. Orkestratör snapshot'ın sonuna gelene
    /// kadar koşturmalı, yoksa kutu "veri tamam" görünürken kimse giriş yapamaz.
    /// </summary>
    [Fact]
    public async Task Identity_channel_should_run_until_the_snapshot_ends()
    {
        await SeedPackageAsync(NewSequence());
        _identityClient.EnqueuePage(hasMore: true);
        _identityClient.EnqueuePage(hasMore: true);
        _identityClient.EnqueuePage(hasMore: false);

        var result = await RunAsync();

        result.Status.ShouldBe(BootstrapOrchestrationStatus.Ready);
        _identityClient.FetchCount.ShouldBe(3);
        _client.LastCompletion!.IsIdentityComplete.ShouldBeTrue();
    }

    /// <summary>
    /// Kimlik kanalı bitmediyse kutu bunu SAKLAMAZ: paketi yine uygular ve raporunda eksikliği
    /// bildirir. Kararı bulut verir — kutu kendini hazır ilan edemez.
    /// </summary>
    [Fact]
    public async Task Unfinished_identity_channel_should_be_reported_as_incomplete()
    {
        await SeedPackageAsync(NewSequence());
        _identityClient.FailNextFetch = true;

        await RunAsync();

        _client.LastCompletion!.IsIdentityComplete.ShouldBeFalse();
        _client.LastCompletion.Sections.Single().AppliedRecordCount.ShouldBe(1);
    }

    [Fact]
    public async Task Catalog_channel_should_run_until_the_snapshot_ends()
    {
        await SeedPackageAsync(NewSequence());
        _catalogClient.EnqueuePage(hasMore: true);
        _catalogClient.EnqueuePage(hasMore: false);

        var result = await RunAsync();

        result.Status.ShouldBe(BootstrapOrchestrationStatus.Ready);
        _catalogClient.FetchCount.ShouldBe(2);
        _client.LastCompletion!.IsCatalogComplete.ShouldBeTrue();
    }

    [Fact]
    public async Task Unfinished_catalog_channel_should_be_reported_as_incomplete()
    {
        await SeedPackageAsync(NewSequence());
        _catalogClient.FailNextFetch = true;

        await RunAsync();

        _client.LastCompletion!.IsCatalogComplete.ShouldBeFalse();
        _client.LastCompletion.Sections.Single().AppliedRecordCount.ShouldBe(1);
    }

    /* ========================================
     * ÇALIŞMAMASI GEREKEN DURUMLAR
     * ======================================== */

    [Fact]
    public async Task Activated_box_should_not_run_the_transfer_again()
    {
        await SeedPackageAsync(NewSequence());
        _identityStore.Provision(_boxId, _ouId, activationPending: false);

        var result = await RunAsync();

        result.Status.ShouldBe(BootstrapOrchestrationStatus.NotNeeded);
        _client.LastCompletion.ShouldBeNull();
        _client.ChunkRequestCount.ShouldBe(0);
    }

    [Fact]
    public async Task Unprovisioned_box_should_wait_instead_of_failing()
    {
        _identityStore.Identity = null;

        (await RunAsync()).Status.ShouldBe(BootstrapOrchestrationStatus.NotProvisioned);
        _client.LastCompletion.ShouldBeNull();
    }

    /* ========================================
     * BULUTUN KARARI BAĞLAYICI
     * ======================================== */

    [Fact]
    public async Task Cloud_rejection_should_surface_with_its_failure_code()
    {
        await SeedPackageAsync(NewSequence());
        _client.CompletionResult = new BootstrapCompletionResultDto
        {
            IsReady = false,
            FailureCode = SyncErrorCodes.BootstrapRequiredSectionMissing,
            MissingSections = { "Orders" }
        };

        var result = await RunAsync();

        result.Status.ShouldBe(BootstrapOrchestrationStatus.Rejected);
        result.FailureCode.ShouldBe(SyncErrorCodes.BootstrapRequiredSectionMissing);
    }

    /// <summary>
    /// Bölüm toplamı manifestle tutmazsa kutu tamamlama raporu GÖNDERMEZ. Ready kararını bulut yalnız
    /// bu raporla verir; rapor yoksa kutu Ready olamaz ve aktivasyon beklemede kalır.
    /// </summary>
    [Fact]
    public async Task Should_Not_Report_Completion_When_Record_Count_Mismatches()
    {
        await SeedPackageAsync(NewSequence(), NewSequence());
        _client.Manifest.Sections.Single(x => x.Name == "OrderSequences").RecordCount = 3;

        await WithUnitOfWorkAsync(async () =>
            (await Should.ThrowAsync<BusinessException>(() => _orchestrator.RunOnceAsync()))
                .Code.ShouldBe(SyncErrorCodes.BootstrapRecordCountMismatch));

        _client.LastCompletion.ShouldBeNull();
        (await _identityStore.ReadAsync()).ShouldNotBeNull().ActivationPending.ShouldBeTrue();
    }

    /* ========================================
     * YARDIMCILAR
     * ======================================== */

    private async Task<BootstrapOrchestrationResult> RunAsync()
    {
        BootstrapOrchestrationResult result = null!;

        await WithUnitOfWorkAsync(async () => result = await _orchestrator.RunOnceAsync());

        return result;
    }

    private OrderSequence NewSequence() =>
        new(Guid.NewGuid(), _ouId, Guid.NewGuid(), DateTime.UtcNow.Date);

    /// <summary>
    /// Paketi gerçek satır serileştirmesiyle kök grup akışı olarak kurar; entity'ler veritabanına
    /// YAZILMAZ, yalnız EF entry'si üzerinden satıra çevrilir (import testleriyle aynı desen).
    /// </summary>
    private async Task SeedPackageAsync(params OrderSequence[] sequences)
    {
        System.Collections.Generic.List<BootstrapRootGroup> groups = null!;

        await WithUnitOfWorkAsync(async () => groups = await BootstrapTestPackage.RootsAsync(ServiceProvider, sequences));

        _client.SetSection(
            "OrderSequences",
            await BootstrapTestPackage.CompressAsync(groups),
            sequences.Length);

        _client.Manifest.PackageId = Guid.NewGuid();
        _client.Manifest.BranchBoxId = _boxId;
        _client.Manifest.OrganizationUnitId = _ouId;
        _client.Manifest.TenantId = null;
        _client.Manifest.ProtocolVersion = BootstrapProtocol.Version;
        _client.Manifest.SchemaVersion = BootstrapSchemaVersion.Unknown;
    }
}
