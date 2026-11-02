using System;
using System.Threading.Tasks;
using Microsoft.Extensions.DependencyInjection;
using Restaurant.BranchBox.Cloud;
using Restaurant.Devices.Enums;
using Restaurant.Shared.Data;
using Restaurant.Sync.Dtos;
using Restaurant.Sync.Entities;
using Shouldly;
using Volo.Abp.Domain.Repositories;
using Volo.Abp.MultiTenancy;
using Volo.Abp.Uow;
using Xunit;

namespace Restaurant.BranchBox.Tests;

/// <summary>
/// Kutunun buluta bildirdiği aktarım telemetrisi.
///
/// <para>
/// Test <b>entegrasyon</b> olmak zorunda: doğrulanan asıl şey, heartbeat'in arka plan
/// worker'ından çağrıldığında koşu kaydını okuyabilmesi. Koşu <c>IMultiOrganizationUnit</c>
/// filtresine tabi ve worker'da ortamda ne kiracı ne şube var; sahte bir sağlayıcıyla yazılmış
/// birim testi tam da kırılan yeri (filtre) atlardı — ilerleme sessizce sıfır görünürdü.
/// </para>
/// </summary>
public class BranchBoxHeartbeatCollector_Tests : BranchBoxIntegrationTestBase
{
    [Fact]
    public async Task Collect_Should_Report_Bootstrap_Progress_Of_Running_Import()
    {
        var startedAt = new DateTime(2026, 9, 10, 6, 0, 0, DateTimeKind.Utc);
        var appliedAt = new DateTime(2026, 9, 10, 6, 30, 0, DateTimeKind.Utc);
        var watermark = new DateTime(2026, 9, 10, 5, 55, 0, DateTimeKind.Utc);
        var packageId = Guid.NewGuid();

        await SeedRunAsync(run =>
        {
            var applied = run.GetOrAddCheckpoint("Catalog");
            applied.RecordDownloadedChunk(0);
            applied.MarkApplied(1_250, appliedAt);

            // İndirmesi başlamış ama henüz uygulanmamış bölüm: "o an işlenen" budur.
            run.GetOrAddCheckpoint("Orders").RecordDownloadedChunk(0);
        }, packageId, startedAt, watermark);

        var telemetry = await CollectAsync();

        telemetry.Bootstrap.ShouldNotBeNull();
        telemetry.Bootstrap!.PackageId.ShouldBe(packageId);
        telemetry.Bootstrap.RunStatus.ShouldBe(BranchBoxBootstrapRunStatus.Running);
        telemetry.Bootstrap.AppliedSectionCount.ShouldBe(1);
        telemetry.Bootstrap.AppliedRecordCount.ShouldBe(1_250);
        telemetry.Bootstrap.CurrentSectionName.ShouldBe("Orders");
        telemetry.Bootstrap.StartedAt.ShouldBe(startedAt);
        telemetry.Bootstrap.LastAppliedAt.ShouldBe(appliedAt);
        telemetry.Bootstrap.FinalWatermark.ShouldBe(watermark);
        telemetry.Bootstrap.FailureCode.ShouldBeNull();
    }

    /// <summary>
    /// Kutuda hiç koşu yoksa alan HİÇ gönderilmez. "Koşu yok" ile "sıfır ilerleme" farklı
    /// şeyler: sıfır göndermek bulutta en son bilinen ilerlemenin üzerine yazardı.
    /// </summary>
    [Fact]
    public async Task Collect_Should_Omit_Bootstrap_When_Box_Has_No_Run()
    {
        var telemetry = await CollectAsync();

        telemetry.Bootstrap.ShouldBeNull();

        // "Koşu yok" bir HATA değildir: hata özetine yazılması, kurulmamış her kutuyu bulutta
        // arızalı gösterirdi. (Özetin kendisi boş olmayabilir; test host'unda kuyruk/terminal
        // okuması ayrıca uyarı üretiyor.)
        (telemetry.LastErrorSummary ?? string.Empty)
            .ShouldNotContain("aktarım", Case.Insensitive);
    }

    /// <summary>
    /// Başarısız koşunun maskelenmiş kodu buluta gider; bulut, kutunun yeniden denerken
    /// takılıp takılmadığını başka hiçbir kanaldan göremez.
    /// </summary>
    [Fact]
    public async Task Collect_Should_Report_Masked_Failure_Code()
    {
        await SeedRunAsync(run => run.MarkFailed("Sync:Bootstrap:SectionHashMismatch"));

        var telemetry = await CollectAsync();

        telemetry.Bootstrap.ShouldNotBeNull();
        telemetry.Bootstrap!.RunStatus.ShouldBe(BranchBoxBootstrapRunStatus.Failed);
        telemetry.Bootstrap.FailureCode.ShouldBe("Sync:Bootstrap:SectionHashMismatch");
    }

    // Kutu buluta komut göndermez; bulutun okuduğu dört komut alanı yerinde kalır ve sabit gider.
    [Fact]
    public async Task Should_Send_Fixed_Values_In_Command_Fields()
    {
        var telemetry = await CollectAsync();

        telemetry.PendingSyncCommandCount.ShouldBe(0);
        telemetry.DeadLetteredSyncCommandCount.ShouldBe(0);
        telemetry.OldestPendingSyncCommandAgeSeconds.ShouldBeNull();
        telemetry.LastCommandSyncSuccessAt.ShouldBeNull();
    }

    /* ========================================
     * YARDIMCILAR
     * ======================================== */

    private async Task<BranchBoxHeartbeatSnapshot> CollectAsync()
    {
        using var scope = ServiceProvider.CreateScope();
        var collector = scope.ServiceProvider.GetRequiredService<IBranchBoxHeartbeatCollector>();

        // Kiracı/şube bilerek DEĞİŞTİRİLMEDEN çağrılıyor: worker'daki durum budur.
        return await collector.CollectAsync(lastCloudError: null, credential: "sır");
    }

    private async Task SeedRunAsync(
        Action<BootstrapRun> arrange,
        Guid? packageId = null,
        DateTime? startedAt = null,
        DateTime? finalWatermark = null)
    {
        using var scope = ServiceProvider.CreateScope();
        var provider = scope.ServiceProvider;
        var currentTenant = provider.GetRequiredService<ICurrentTenant>();
        var currentOu = provider.GetRequiredService<ICurrentOrganizationUnit>();
        var uowManager = provider.GetRequiredService<IUnitOfWorkManager>();

        using (currentTenant.Change(BranchBoxTestData.TenantId))
        {
            currentOu.Change(BranchBoxTestData.OrganizationUnitId);

            using var uow = uowManager.Begin(requiresNew: true);

            var run = new BootstrapRun(
                Guid.NewGuid(),
                packageId ?? Guid.NewGuid(),
                Guid.NewGuid(),
                BranchBoxTestData.OrganizationUnitId,
                BootstrapProtocol.Version,
                "test-schema",
                startedAt ?? new DateTime(2026, 9, 10, 6, 0, 0, DateTimeKind.Utc),
                finalWatermark);

            arrange(run);

            await provider.GetRequiredService<IRepository<BootstrapRun, Guid>>()
                .InsertAsync(run, autoSave: true);

            await uow.CompleteAsync();
        }
    }
}
