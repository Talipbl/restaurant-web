using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Restaurant.Devices.Entities;
using Restaurant.Inventory.Entities;
using Restaurant.Order;
using Restaurant.Order.Entities;
using Restaurant.Sync.Bootstrap;
using Restaurant.Sync.Bootstrap.Payloads;
using Restaurant.Sync.Dtos;
using Restaurant.Sync.Entities;
using Shouldly;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Reflection;
using System.Text.Json;
using System.Threading.Tasks;
using Volo.Abp;
using Volo.Abp.Domain.Repositories;
using Volo.Abp.Guids;
using Volo.Abp.Uow;
using Xunit;
using OrderEntity = Restaurant.Order.Entities.Order;

namespace Restaurant.Sync.Tests.Bootstrap;

/// <summary>
/// Başlangıç paketinin bölümleri partiler hâlinde uygulanır.
///
/// <para>
/// Parti sayısı ve partideki kök sayısı motorun parti dinleyicisinden okunur
/// (<see cref="RecordingBootstrapPartitionListener"/>): dinleyici her commit'i, kök ve kayıt sayısıyla görür.
/// </para>
///
/// <para>
/// <b><c>Orders</c> senaryoları gerçek bulut üretiminden geçer:</b> siparişler (satır, seçili modifiye, iki
/// ödeme, sahiplik geçmişi) şube olarak yazılır, bulutun <c>Orders</c> tanımıyla kök grup akışına çevrilir ve
/// veritabanından silinir. Kutu böylece kimlikleri korunmuş, gerçek biçimli bir paketi boş bir veritabanına
/// uygular.
/// </para>
///
/// <para>
/// <b>Test host'u transaction'ı kapatır</b> (<c>docs/pitfalls.md</c> → iş birimi): yazımın ortasında kesilen
/// partinin satırları burada geri alınmaz, kalır. Bu en kötü durumdur; devamda o partinin yeniden yazılması
/// duplicate üretmemeli.
/// </para>
/// </summary>
public class BootstrapPartitionedImport_Tests : SyncIntegrationTestBase
{
    private const string Section = "OrderSequences";
    private const string Orders = "Orders";

    /// <summary>Her siparişin paketteki bağlı kayıtları ve owned çocukları (<see cref="SeedOrdersAsync"/>).</summary>
    private const int PaymentsPerOrder = 2;
    private const int TransfersPerOrder = 1;
    private const int LinesPerOrder = 1;
    private const int SelectionsPerOrder = 2;

    private readonly FakeBootstrapClient _client;
    private readonly BootstrapImportService _service;
    private readonly RecordingBootstrapPartitionListener _partitions;
    private readonly BootstrapSyncOptions _options;
    private readonly CapturedLogs _logs;
    private readonly IRepository<BootstrapRun, Guid> _runRepository;
    private readonly IRepository<OrderSequence, Guid> _sequenceRepository;
    private readonly BootstrapExportDefinitions _definitions;
    private readonly IBootstrapProgressProvider _progress;
    private readonly IUnitOfWorkManager _unitOfWorkManager;
    private readonly IGuidGenerator _guidGenerator;

    private readonly Guid _boxId = Guid.NewGuid();
    private readonly Guid _ouId = Guid.NewGuid();

    /// <summary>Sipariş verisi şube olarak yazılırken kutunun olay yakalayıcısının ürettiği olay sayısı.</summary>
    private int _outboxRowsCapturedWhileSeeding;

    public BootstrapPartitionedImport_Tests()
    {
        _client = GetRequiredService<FakeBootstrapClient>();
        _service = GetRequiredService<BootstrapImportService>();
        _partitions = GetRequiredService<RecordingBootstrapPartitionListener>();
        _options = GetRequiredService<IOptions<BootstrapSyncOptions>>().Value;
        _logs = GetRequiredService<CapturedLogs>();
        _runRepository = GetRequiredService<IRepository<BootstrapRun, Guid>>();
        _sequenceRepository = GetRequiredService<IRepository<OrderSequence, Guid>>();
        _definitions = GetRequiredService<BootstrapExportDefinitions>();
        _progress = GetRequiredService<IBootstrapProgressProvider>();
        _unitOfWorkManager = GetRequiredService<IUnitOfWorkManager>();
        _guidGenerator = GetRequiredService<IGuidGenerator>();

        _client.Reset();
        _partitions.Reset();
        _options.PartitionSize = null;
    }

    /* ========================================
     * PARTİ SAYISI
     * ======================================== */

    [Fact]
    public async Task Should_Apply_Section_In_Three_Partitions_When_Roots_Are_Two_And_A_Half_Times_Partition_Size()
    {
        _options.PartitionSize = "4";
        await SeedSequencesAsync(10);

        await RunAsync();

        RootCountsPerPartition().ShouldBe(new[] { 4, 4, 2 });
        await ShouldHaveAppliedAsync(10);
    }

    [Fact]
    public async Task Should_Apply_Section_In_One_Partition_When_Roots_Equal_Partition_Size()
    {
        _options.PartitionSize = "4";
        await SeedSequencesAsync(4);

        await RunAsync();

        RootCountsPerPartition().ShouldBe(new[] { 4 });
        await ShouldHaveAppliedAsync(4);
    }

    [Fact]
    public async Task Should_Apply_Section_In_Two_Partitions_When_Roots_Exceed_Partition_Size_By_One()
    {
        _options.PartitionSize = "4";
        await SeedSequencesAsync(5);

        await RunAsync();

        RootCountsPerPartition().ShouldBe(new[] { 4, 1 });
        await ShouldHaveAppliedAsync(5);
    }

    [Fact]
    public async Task Should_Mark_Empty_Section_Applied_With_Zero_Records()
    {
        _options.PartitionSize = "4";
        await SeedSequencesAsync(0);

        var run = await RunAsync();

        run.Status.ShouldBe(BootstrapRunStatus.Completed);
        _partitions.CommittedIn(Section).ShouldBeEmpty();

        await WithUnitOfWorkAsync(async () =>
        {
            var checkpoint = (await _runRepository.GetAsync(run.Id)).Checkpoints.Single(x => x.SectionName == Section);

            checkpoint.IsApplied.ShouldBeTrue();
            checkpoint.AppliedRecordCount.ShouldBe(0);
        });
    }

    /* ========================================
     * KÖK VE BAĞLI KAYITLAR AYNI PARTİDE
     * ======================================== */

    /// <summary>
    /// Her commit'ten hemen sonra veritabanı okunur: kutudaki her siparişin satırı, seçili modifiyeleri,
    /// iki ödemesi ve sahiplik geçmişi tam olarak oradadır.
    /// </summary>
    [Fact]
    public async Task Should_Hold_Every_Dependent_Of_Each_Stored_Order_After_Each_Partition()
    {
        _options.PartitionSize = "2";
        SetOrdersSection(await SeedOrdersAsync(5));

        var afterEachPartition = new List<StoredOrders>();
        _partitions.OnCommitted(async _ => afterEachPartition.Add(await ReadStoredAsync()));

        await RunAsync();

        afterEachPartition.Select(x => x.Orders.Count).ShouldBe(new[] { 2, 4, 5 });

        foreach (var stored in afterEachPartition)
        {
            foreach (var order in stored.Orders)
            {
                order.Lines.Count.ShouldBe(LinesPerOrder);
                order.Lines.Sum(l => l.SelectedModifiers.Count).ShouldBe(SelectionsPerOrder);
                stored.Payments.Count(p => p.OrderId == order.Id).ShouldBe(PaymentsPerOrder);
                stored.Transfers.Count(t => t.OrderId == order.Id).ShouldBe(TransfersPerOrder);
            }
        }
    }

    [Fact]
    public async Task Should_Hold_No_Dependent_Without_Its_Order_After_Each_Partition()
    {
        _options.PartitionSize = "2";
        SetOrdersSection(await SeedOrdersAsync(5));

        var afterEachPartition = new List<StoredOrders>();
        _partitions.OnCommitted(async _ => afterEachPartition.Add(await ReadStoredAsync()));

        await RunAsync();

        afterEachPartition.Count.ShouldBe(3);

        foreach (var stored in afterEachPartition)
        {
            var orderIds = stored.Orders.Select(o => o.Id).ToHashSet();

            // Boş bir kutu da bu koşulu sağlar; bağlı kayıtların gerçekten yazılmış olduğu ayrıca görülür.
            stored.Payments.Count.ShouldBe(stored.Orders.Count * PaymentsPerOrder);
            stored.Transfers.Count.ShouldBe(stored.Orders.Count * TransfersPerOrder);

            stored.Payments.ShouldAllBe(p => orderIds.Contains(p.OrderId));
            stored.Transfers.ShouldAllBe(t => orderIds.Contains(t.OrderId));
        }
    }

    /* ========================================
     * PARTİ BOYUTU AYARI
     * ======================================== */

    [Fact]
    public async Task Should_Write_2000_Roots_Per_Partition_Without_Warning_When_Setting_Is_Missing()
    {
        await SeedSequencesAsync(2001);

        await RunAsync();

        RootCountsPerPartition().ShouldBe(new[] { 2000, 1 });
        await ShouldHaveAppliedAsync(2001);
        _logs.Entries.ShouldNotContain(x => x.Level == LogLevel.Warning && x.Message.Contains("PartitionSize"));
    }

    [Fact]
    public async Task Should_Write_500_Roots_Per_Partition_When_Setting_Is_500()
    {
        _options.PartitionSize = "500";
        await SeedSequencesAsync(1001);

        await RunAsync();

        RootCountsPerPartition().ShouldBe(new[] { 500, 500, 1 });
        await ShouldHaveAppliedAsync(1001);
    }

    /// <summary>Sıfır, negatif, boş ya da sayı olmayan parti boyutu aktarımı durdurmaz; varsayılanla sürer.</summary>
    [Theory]
    [InlineData("0")]
    [InlineData("-5")]
    [InlineData("")]
    [InlineData("abc")]
    public async Task Should_Fall_Back_To_2000_And_Warn_When_Setting_Is_Invalid(string configured)
    {
        _options.PartitionSize = configured;
        await SeedSequencesAsync(2001);

        await RunAsync();

        RootCountsPerPartition().ShouldBe(new[] { 2000, 1 });
        await ShouldHaveAppliedAsync(2001);
        _logs.Entries.ShouldContain(x => x.Level == LogLevel.Warning && x.Message.Contains("PartitionSize"));
    }

    /* ========================================
     * KESİNTİDEN DEVAM
     * ======================================== */

    [Fact]
    public async Task Should_Keep_Committed_Partitions_When_Process_Stops_After_A_Partition()
    {
        _options.PartitionSize = "2";
        var groups = await SeedOrdersAsync(5);
        SetOrdersSection(groups);

        await InterruptAfterCommitAsync(partitionIndex: 1);

        var stored = await ReadStoredAsync();
        stored.Orders.Select(o => o.Id).ShouldBe(RootIds(groups.Take(4)), ignoreOrder: true);
        stored.Payments.Count.ShouldBe(4 * PaymentsPerOrder);
        stored.Transfers.Count.ShouldBe(4 * TransfersPerOrder);

        var checkpoint = await GetOrdersCheckpointAsync();
        checkpoint.IsApplied.ShouldBeFalse();
        checkpoint.AppliedRecordCount.ShouldBe(BootstrapTestPackage.CountRecords(groups.Take(4)));
    }

    /// <summary>
    /// Kalıcı partilerin siparişlerine kutuda bir iz bırakılır (sipariş numarası); devam onları yeniden
    /// yazsaydı iz paketteki değerle ezilirdi.
    /// </summary>
    [Fact]
    public async Task Should_Resume_From_Next_Partition_Without_Rewriting_Committed_Ones()
    {
        _options.PartitionSize = "2";
        var groups = await SeedOrdersAsync(5);
        SetOrdersSection(groups);

        await InterruptAfterCommitAsync(partitionIndex: 1);
        await MarkStoredOrdersAsync("KALICI-");
        _partitions.Reset();

        var run = await RunAsync();

        run.Status.ShouldBe(BootstrapRunStatus.Completed);
        _partitions.Written.Where(x => x.SectionName == Orders).Select(x => (x.PartitionIndex, x.RootCount))
            .ShouldBe(new[] { (2, 1) });

        var stored = await ReadStoredAsync();
        stored.Orders.Count.ShouldBe(5);
        stored.Orders.Where(o => RootIds(groups.Take(4)).Contains(o.Id)).ShouldAllBe(o => o.OrderNumber.StartsWith("KALICI-"));
        stored.Orders.Single(o => o.Id == RootIds(groups.Skip(4)).Single()).OrderNumber.ShouldNotStartWith("KALICI-");
        stored.Payments.Count.ShouldBe(5 * PaymentsPerOrder);
    }

    /// <summary>
    /// Risk 4, senaryo 1: bölüm diskte doğrulandıktan sonra uygulama buluta bağlı değil. Bağlantı <c>Orders</c>
    /// uygulanırken koparsa <c>Orders</c> biter, koşu sonraki bulut çağrısında (sonraki bölümün indirmesi)
    /// düşer; bağlantı dönünce <c>Orders</c> yeniden yazılmaz.
    /// </summary>
    [Fact]
    public async Task Should_Resume_Without_Rewriting_Orders_When_Cloud_Drops_During_Orders_Apply()
    {
        _options.PartitionSize = "2";
        SetOrdersSection(await SeedOrdersAsync(5));
        await SeedSequencesAsync(3);
        OrderSections(Orders, Section);

        _partitions.OnCommitted(partition =>
        {
            if (partition.SectionName == Orders && partition.PartitionIndex == 0)
            {
                _client.FailAfterChunkRequests(0);
            }

            return Task.CompletedTask;
        });

        await WithUnitOfWorkAsync(async () =>
            await Should.ThrowAsync<HttpRequestException>(() => _service.RunAsync(_boxId, null, _ouId)));

        _partitions.CommittedIn(Orders).Count.ShouldBe(3);
        (await GetOrdersCheckpointAsync()).IsApplied.ShouldBeTrue();
        (await GetRunAsync()).Status.ShouldBe(BootstrapRunStatus.Failed);

        _client.RestoreConnection();
        _partitions.Reset();

        var run = await RunAsync();

        run.Status.ShouldBe(BootstrapRunStatus.Completed);
        _partitions.Written.ShouldNotContain(x => x.SectionName == Orders);
        _partitions.CommittedIn(Section).Sum(x => x.RootCount).ShouldBe(3);
        (await ReadStoredAsync()).Orders.Count.ShouldBe(5);
    }

    /// <summary>
    /// Risk 4, senaryo 2: bağlantı <c>Orders</c> indirilirken koparsa hiçbir parti yazılmaz; bağlantı dönünce
    /// indirme kaldığı chunk'tan sürer.
    /// </summary>
    [Fact]
    public async Task Should_Write_No_Partition_And_Resume_Download_When_Cloud_Drops_During_Orders_Download()
    {
        _options.PartitionSize = "2";
        SetOrdersSection(await SeedOrdersAsync(5), chunkSize: 256);
        var chunkCount = _client.Manifest.Sections.Single(x => x.Name == Orders).ChunkCount;
        chunkCount.ShouldBeGreaterThan(3);

        _client.FailAfterChunkRequests(2);

        await WithUnitOfWorkAsync(async () =>
            await Should.ThrowAsync<HttpRequestException>(() => _service.RunAsync(_boxId, null, _ouId)));

        _partitions.Written.ShouldBeEmpty();
        (await ReadStoredAsync()).Orders.ShouldBeEmpty();
        (await GetOrdersCheckpointAsync()).DownloadedChunkCount.ShouldBe(2);

        _client.RestoreConnection();
        var requestsBeforeResume = _client.ChunkRequestCount;

        var run = await RunAsync();

        run.Status.ShouldBe(BootstrapRunStatus.Completed);
        (_client.ChunkRequestCount - requestsBeforeResume).ShouldBe(chunkCount - 2);
        (await ReadStoredAsync()).Orders.Count.ShouldBe(5);
    }

    /// <summary>
    /// Parti 1'in satırları yazıldı, kontrol noktası yazılmadan kesildi. Test host'unda satırlar kalır (transaction
    /// yok): devam aynı satırların üzerine yazmalı, kopya üretmemelidir.
    /// </summary>
    [Fact]
    public async Task Should_Rewrite_Interrupted_Partition_Without_Duplicates()
    {
        _options.PartitionSize = "2";
        var groups = await SeedOrdersAsync(5);
        SetOrdersSection(groups);

        _partitions.FailBeforeCheckpoint(Orders, 1);

        await WithUnitOfWorkAsync(async () =>
            await Should.ThrowAsync<SimulatedInterruptionException>(() => _service.RunAsync(_boxId, null, _ouId)));

        // Kesilen partinin satırları kaldı: devam gerçekten var olan satırların üzerine yazacak.
        (await ReadStoredAsync()).Orders.Count.ShouldBe(4, "test host'u transaction açmadığı için kesilen parti geri alınmaz");
        (await GetOrdersCheckpointAsync()).AppliedRecordCount.ShouldBe(BootstrapTestPackage.CountRecords(groups.Take(2)));

        await SimulateProcessDeathAsync();
        _partitions.Reset();

        (await RunAsync()).Status.ShouldBe(BootstrapRunStatus.Completed);

        _partitions.Written.Where(x => x.SectionName == Orders).Select(x => x.PartitionIndex).ShouldBe(new[] { 1, 2 });

        var stored = await ReadStoredAsync();
        stored.Orders.Count.ShouldBe(5);
        stored.Lines.ShouldBe(5 * LinesPerOrder);
        stored.Selections.ShouldBe(5 * SelectionsPerOrder);
        stored.Payments.Count.ShouldBe(5 * PaymentsPerOrder);
        stored.Payments.Select(p => p.Id).Distinct().Count().ShouldBe(5 * PaymentsPerOrder);
        stored.Transfers.Count.ShouldBe(5 * TransfersPerOrder);
    }

    /// <summary>
    /// Aynı içerik önce kesintisiz, sonra iki kez kesilerek (biri commit'ten sonra, biri yazım ortasında)
    /// uygulanır; paketin yazdığı her tablonun satır sayısı aynıdır. Paket kimliği ikinci koşuda yenilenir:
    /// paket başına tek koşu vardır.
    /// </summary>
    [Fact]
    public async Task Should_Store_Same_Row_Counts_As_Uninterrupted_Run_When_Run_Was_Interrupted()
    {
        _options.PartitionSize = "2";
        var groups = await SeedOrdersAsync(5);

        SetOrdersSection(groups);
        (await RunAsync()).Status.ShouldBe(BootstrapRunStatus.Completed);
        var uninterrupted = (await ReadStoredAsync()).RowCounts();

        await DeleteOrderDataAsync();
        SetOrdersSection(groups);

        await InterruptAfterCommitAsync(partitionIndex: 0);

        _partitions.FailBeforeCheckpoint(Orders, 2);
        await WithUnitOfWorkAsync(async () =>
            await Should.ThrowAsync<SimulatedInterruptionException>(() => _service.RunAsync(_boxId, null, _ouId)));
        await SimulateProcessDeathAsync();

        (await RunAsync()).Status.ShouldBe(BootstrapRunStatus.Completed);

        (await ReadStoredAsync()).RowCounts().ShouldBe(uninterrupted);
    }

    [Fact]
    public async Task Should_Complete_Without_Count_Mismatch_When_Partitions_Committed_Before_Interruption()
    {
        _options.PartitionSize = "2";
        var groups = await SeedOrdersAsync(5);
        SetOrdersSection(groups);

        await InterruptAfterCommitAsync(partitionIndex: 0);

        var run = await RunAsync();

        run.Status.ShouldBe(BootstrapRunStatus.Completed);
        run.FailureCode.ShouldBeNull();

        var checkpoint = await GetOrdersCheckpointAsync();
        checkpoint.IsApplied.ShouldBeTrue();
        checkpoint.AppliedRecordCount.ShouldBe(BootstrapTestPackage.CountRecords(groups));
        checkpoint.AppliedRecordCount.ShouldBe(_client.Manifest.Sections.Single(x => x.Name == Orders).RecordCount);
    }

    /* ========================================
     * KAYIT SAYISI UYUŞMAZLIĞI
     * ======================================== */

    [Fact]
    public async Task Should_Fail_Run_With_Record_Count_Mismatch_When_Section_Total_Differs_From_Manifest()
    {
        _options.PartitionSize = "2";
        var groups = await SeedOrdersAsync(5);
        SetOrdersSection(groups, recordCount: BootstrapTestPackage.CountRecords(groups) + 1);

        await ShouldFailWithAsync(SyncErrorCodes.BootstrapRecordCountMismatch);

        var run = await GetRunAsync();
        run.Status.ShouldBe(BootstrapRunStatus.Failed);
        run.FailureCode.ShouldBe(SyncErrorCodes.BootstrapRecordCountMismatch);
        run.IsSectionApplied(Orders).ShouldBeFalse();
    }

    [Fact]
    public async Task Should_Keep_Committed_Partitions_When_Record_Count_Mismatches()
    {
        _options.PartitionSize = "2";
        var groups = await SeedOrdersAsync(5);
        SetOrdersSection(groups, recordCount: BootstrapTestPackage.CountRecords(groups) + 1);

        await ShouldFailWithAsync(SyncErrorCodes.BootstrapRecordCountMismatch);

        var stored = await ReadStoredAsync();
        stored.Orders.Select(o => o.Id).ShouldBe(RootIds(groups), ignoreOrder: true);
        stored.Payments.Count.ShouldBe(5 * PaymentsPerOrder);
        stored.Transfers.Count.ShouldBe(5 * TransfersPerOrder);

        (await GetOrdersCheckpointAsync()).AppliedRecordCount.ShouldBe(BootstrapTestPackage.CountRecords(groups));
    }

    /// <summary>
    /// Sayı uyuşmazlığı yeni paketle düzeltilir. Yeni paket aynı kayıtları (değişmiş bir alanla) taşır; kalıcı
    /// partilerin kayıtlarının üzerine yazılır, kopya oluşmaz.
    /// </summary>
    [Fact]
    public async Task Should_Overwrite_Without_Duplicates_When_New_Package_Follows_Count_Mismatch()
    {
        _options.PartitionSize = "2";
        var groups = await SeedOrdersAsync(5);
        SetOrdersSection(groups, recordCount: BootstrapTestPackage.CountRecords(groups) + 1);

        await ShouldFailWithAsync(SyncErrorCodes.BootstrapRecordCountMismatch);

        foreach (var group in groups)
        {
            SetValue(group.Row, nameof(OrderEntity.OrderNumber), "YENI-" + group.Row.Values["OrderNumber"].GetString());
        }

        SetOrdersSection(groups);

        (await RunAsync()).Status.ShouldBe(BootstrapRunStatus.Completed);

        var stored = await ReadStoredAsync();
        stored.Orders.Count.ShouldBe(5);
        stored.Orders.ShouldAllBe(o => o.OrderNumber.StartsWith("YENI-"));
        stored.Lines.ShouldBe(5 * LinesPerOrder);
        stored.Selections.ShouldBe(5 * SelectionsPerOrder);
        stored.Payments.Count.ShouldBe(5 * PaymentsPerOrder);
        stored.Transfers.Count.ShouldBe(5 * TransfersPerOrder);
    }

    /* ========================================
     * İLERLEMENİN GÖRÜNMESİ
     * ======================================== */

    /// <summary>Durum ucunun ve heartbeat'in okuduğu sağlayıcı, her commit'ten sonra okunur.</summary>
    [Fact]
    public async Task Should_Increase_Applied_Record_Count_In_Progress_After_Each_Orders_Partition()
    {
        _options.PartitionSize = "2";
        var groups = await SeedOrdersAsync(5);
        SetOrdersSection(groups);

        var progressAfterEachPartition = new List<BootstrapProgressDto>();
        _partitions.OnCommitted(async _ => progressAfterEachPartition.Add(await ReadProgressAsync()));

        await RunAsync();

        progressAfterEachPartition.Select(x => x.AppliedRecordCount).ShouldBe(new[]
        {
            BootstrapTestPackage.CountRecords(groups.Take(2)),
            BootstrapTestPackage.CountRecords(groups.Take(4)),
            BootstrapTestPackage.CountRecords(groups)
        });
        progressAfterEachPartition.ShouldAllBe(x => x.Status == BootstrapRunStatus.Running && x.LastAppliedAt != null);
        progressAfterEachPartition.ShouldAllBe(x => x.AppliedSectionCount == 0);
    }

    /* ========================================
     * KORUNAN DAVRANIŞLAR
     * ======================================== */

    /// <summary>
    /// Tamamlanmış paket yeniden uygulanınca hiçbir parti yazılmaz, chunk istenmez; kutuda yerelde değişmiş
    /// bir alan paketteki değerle ezilmez.
    /// </summary>
    [Fact]
    public async Task Should_Write_Nothing_When_Completed_Package_Is_Applied_Again()
    {
        _options.PartitionSize = "2";
        SetOrdersSection(await SeedOrdersAsync(5));

        (await RunAsync()).Status.ShouldBe(BootstrapRunStatus.Completed);
        var countsAfterFirstRun = (await ReadStoredAsync()).RowCounts();
        await MarkStoredOrdersAsync("YEREL-");
        var chunkRequests = _client.ChunkRequestCount;
        _partitions.Reset();

        (await RunAsync()).Status.ShouldBe(BootstrapRunStatus.Completed);

        _partitions.Written.ShouldBeEmpty();
        _client.ChunkRequestCount.ShouldBe(chunkRequests);

        var stored = await ReadStoredAsync();
        stored.RowCounts().ShouldBe(countsAfterFirstRun);
        stored.Orders.ShouldAllBe(o => o.OrderNumber.StartsWith("YEREL-"));
    }

    [Fact]
    public async Task Should_Not_Queue_Device_Command_When_History_Orders_Are_Imported()
    {
        _options.PartitionSize = "2";
        SetOrdersSection(await SeedOrdersAsync(5));
        var before = await CountAllAsync<DeviceCommand>();

        (await RunAsync()).Status.ShouldBe(BootstrapRunStatus.Completed);

        (await ReadStoredAsync()).Orders.Count.ShouldBe(5);
        (await CountAllAsync<DeviceCommand>()).ShouldBe(before);
    }

    [Fact]
    public async Task Should_Not_Write_Stock_Transaction_When_History_Orders_Are_Imported()
    {
        _options.PartitionSize = "2";
        SetOrdersSection(await SeedOrdersAsync(5));
        var before = await CountAllAsync<StockTransaction>();

        (await RunAsync()).Status.ShouldBe(BootstrapRunStatus.Completed);

        (await ReadStoredAsync()).Orders.Count.ShouldBe(5);
        (await CountAllAsync<StockTransaction>()).ShouldBe(before);
    }

    /// <summary>
    /// Aynı siparişleri şube olarak yazmak bu host'ta olay üretir (yakalayıcı açık); paketle yazmak üretmez.
    /// </summary>
    [Fact]
    public async Task Should_Not_Write_Sync_Event_When_History_Orders_Are_Imported()
    {
        _options.PartitionSize = "2";
        SetOrdersSection(await SeedOrdersAsync(5));
        _outboxRowsCapturedWhileSeeding.ShouldBeGreaterThan(0, "yakalayıcı bu host'ta sipariş yazımını görmeli");
        (await CountAllAsync<SyncEventOutbox>()).ShouldBe(0);

        (await RunAsync()).Status.ShouldBe(BootstrapRunStatus.Completed);

        (await ReadStoredAsync()).Orders.Count.ShouldBe(5);
        (await CountAllAsync<SyncEventOutbox>()).ShouldBe(0);
    }

    /// <summary>
    /// P0. Parti 1'deki bir kaydın kiracısı başka: parti 1 hiç yazılmaz (aynı partideki kapsam içi sipariş dâhil),
    /// parti 0 kalıcı kalır. Kiracı filtresi okumada kapalıdır; başka kiracının satırı filtreyle gizlenmiş olamaz.
    /// </summary>
    [Theory]
    [InlineData("Order")]
    [InlineData("Payment")]
    public async Task Should_Not_Write_Partition_And_Fail_With_Scope_Error_When_Row_Has_Other_Tenant(string tamperedRow)
    {
        _options.PartitionSize = "2";
        var groups = await SeedOrdersAsync(5);
        var row = tamperedRow == "Order" ? groups[3].Row : AttachedRows<Payment>(groups[3])[0];
        SetValue(row, "TenantId", Guid.NewGuid());
        SetOrdersSection(groups);

        await ShouldFailWithAsync(SyncErrorCodes.BootstrapPackageScopeMismatch);

        await ShouldHaveWrittenOnlyFirstPartitionAsync(groups);
    }

    /// <summary>P0. Parti 1'deki bir kaydın şubesi komşu şube: parti 1 hiç yazılmaz, parti 0 kalır.</summary>
    [Theory]
    [InlineData("Order")]
    [InlineData("OrderOwnershipTransfer")]
    public async Task Should_Not_Write_Partition_And_Fail_With_Scope_Error_When_Row_Has_Other_Branch(string tamperedRow)
    {
        _options.PartitionSize = "2";
        var groups = await SeedOrdersAsync(5);
        var row = tamperedRow == "Order" ? groups[3].Row : AttachedRows<OrderOwnershipTransfer>(groups[3])[0];
        SetValue(row, "OrganizationUnitId", Guid.NewGuid());
        SetOrdersSection(groups);

        await ShouldFailWithAsync(SyncErrorCodes.BootstrapPackageScopeMismatch);

        await ShouldHaveWrittenOnlyFirstPartitionAsync(groups);
    }

    /// <summary>
    /// P0. Ödemenin şube alanı yok; onu şubeye bağlayan şey, şube denetiminden geçmiş köküdür. Başka bir
    /// siparişe (burada komşu şubenin siparişi) işaret eden ödeme kapsam ihlalidir.
    /// </summary>
    [Fact]
    public async Task Should_Not_Write_Partition_When_Dependent_Points_To_Another_Root()
    {
        _options.PartitionSize = "2";
        var groups = await SeedOrdersAsync(5);
        var payment = AttachedRows<Payment>(groups[3])[0];
        var paymentId = payment.Values["Id"].GetGuid();
        SetValue(payment, nameof(Payment.OrderId), Guid.NewGuid());
        SetOrdersSection(groups);

        await ShouldFailWithAsync(SyncErrorCodes.BootstrapPackageScopeMismatch);

        await ShouldHaveWrittenOnlyFirstPartitionAsync(groups);
        (await ReadStoredAsync()).Payments.ShouldNotContain(p => p.Id == paymentId);
    }

    /// <summary>Ödeme köke yabancı anahtarı dışında bir alanla bağlanırsa parti 0 dâhil hiçbir parti yazılmaz.</summary>
    [Theory]
    [InlineData("Id")]                                   // ödemenin kimliği kökün kimliğine eşitlenir
    [InlineData(nameof(Payment.ReceivedByUserId))]       // Guid alan kökü, gerçek yabancı anahtar başka siparişi gösterir
    [InlineData("ParentOrderId")]                        // ödemede böyle bir alan yok
    [InlineData("")]
    [InlineData(nameof(Payment.Amount))]                 // Guid olmayan alan
    public async Task Should_Not_Write_Partition_And_Fail_With_Scope_Error_When_Dependent_Declares_Forged_Link(string linkProperty)
    {
        _options.PartitionSize = "2";
        var groups = await SeedOrdersAsync(4);
        var rootId = groups[0].Row.Values["Id"].GetGuid();
        var payments = groups[0].Attached.Single(a => a.Type == typeof(Payment).FullName);
        payments.LinkProperty = linkProperty;

        if (linkProperty == "Id")
        {
            // Kimlik tekil olduğu için kökün kimliğini yalnız bir ödeme taşıyabilir.
            payments.Rows.RemoveRange(1, payments.Rows.Count - 1);
            SetValue(payments.Rows[0], "Id", rootId);
        }
        else if (linkProperty == nameof(Payment.ReceivedByUserId))
        {
            foreach (var payment in payments.Rows)
            {
                SetValue(payment, nameof(Payment.ReceivedByUserId), rootId);
                SetValue(payment, nameof(Payment.OrderId), Guid.NewGuid());
            }
        }

        SetOrdersSection(groups);
        var before = (await ReadStoredAsync()).RowCounts();

        await ShouldFailWithAsync(SyncErrorCodes.BootstrapPackageScopeMismatch);

        _partitions.CommittedIn(Orders).ShouldBeEmpty();
        (await ReadStoredAsync()).RowCounts().ShouldBe(before);
    }

    /// <summary>
    /// Yalnız son chunk bozuk: ilk chunk'lar sağlam olduğu için içerik akış olarak okunsaydı ilk partiler
    /// yazılabilirdi. Özet bütün bölüm için partilerden önce doğrulanır.
    /// </summary>
    [Fact]
    public async Task Should_Write_No_Partition_When_Section_Digest_Does_Not_Match()
    {
        _options.PartitionSize = "2";
        SetOrdersSection(await SeedOrdersAsync(5), chunkSize: 256);
        var chunkCount = _client.Manifest.Sections.Single(x => x.Name == Orders).ChunkCount;
        chunkCount.ShouldBeGreaterThan(1);
        _client.CorruptChunk(chunkCount - 1);

        await ShouldFailWithAsync(SyncErrorCodes.BootstrapHashMismatch);

        _partitions.Written.ShouldBeEmpty();
        (await ReadStoredAsync()).Orders.ShouldBeEmpty();
        (await GetOrdersCheckpointAsync()).AppliedRecordCount.ShouldBe(0);
    }

    /* ========================================
     * YARDIMCILAR
     * ======================================== */

    private int[] RootCountsPerPartition() =>
        _partitions.CommittedIn(Section).Select(x => x.RootCount).ToArray();

    private async Task<BootstrapRun> RunAsync()
    {
        BootstrapRun run = null!;
        await WithUnitOfWorkAsync(async () => run = await _service.RunAsync(_boxId, null, _ouId));

        return run;
    }

    private async Task ShouldFailWithAsync(string errorCode)
    {
        await WithUnitOfWorkAsync(async () =>
            (await Should.ThrowAsync<BusinessException>(() => _service.RunAsync(_boxId, null, _ouId)))
                .Code.ShouldBe(errorCode));

        (await GetRunAsync()).FailureCode.ShouldBe(errorCode);
    }

    /// <summary>
    /// Parti <paramref name="partitionIndex"/> commit edildikten sonra süreç ölür. Gerçek süreç ölümünde hata yolu
    /// çalışmaz: koşu <c>Running</c> kalır. Testin istisnası koşuyu <c>Failed</c> yazdığı için durum geri alınır.
    /// </summary>
    private async Task InterruptAfterCommitAsync(int partitionIndex)
    {
        _partitions.FailAfterCommit(Orders, partitionIndex);

        await WithUnitOfWorkAsync(async () =>
            await Should.ThrowAsync<SimulatedInterruptionException>(() => _service.RunAsync(_boxId, null, _ouId)));

        await SimulateProcessDeathAsync();
    }

    private async Task SimulateProcessDeathAsync()
    {
        using var uow = _unitOfWorkManager.Begin(requiresNew: true, isTransactional: false);

        var db = await BootstrapDbContextResolver.GetDbContextAsync(ServiceProvider, typeof(BootstrapRun));
        await db.Set<BootstrapRun>().Where(x => x.Status != BootstrapRunStatus.Completed).ExecuteUpdateAsync(s => s
            .SetProperty(x => x.Status, BootstrapRunStatus.Running)
            .SetProperty(x => x.FailureCode, (string?)null));

        await uow.CompleteAsync();
    }

    private async Task<BootstrapRun> GetRunAsync()
    {
        using var uow = _unitOfWorkManager.Begin(requiresNew: true, isTransactional: false);

        var run = (await _runRepository.GetListAsync()).OrderByDescending(x => x.StartedAt).First();
        await uow.CompleteAsync();

        return run;
    }

    private async Task<BootstrapCheckpoint> GetOrdersCheckpointAsync() =>
        (await GetRunAsync()).Checkpoints.Single(x => x.SectionName == Orders);

    private async Task<BootstrapProgressDto> ReadProgressAsync()
    {
        using var uow = _unitOfWorkManager.Begin(requiresNew: true, isTransactional: false);

        var progress = await _progress.GetAsync();
        await uow.CompleteAsync();

        return progress;
    }

    private async Task ShouldHaveAppliedAsync(int expected)
    {
        await WithUnitOfWorkAsync(async () =>
        {
            (await _sequenceRepository.GetListAsync(x => x.OrganizationUnitId == _ouId)).Count.ShouldBe(expected);

            var run = (await _runRepository.GetListAsync()).Single();
            run.Status.ShouldBe(BootstrapRunStatus.Completed);
            run.Checkpoints.Single(x => x.SectionName == Section).AppliedRecordCount.ShouldBe(expected);
        });

        _partitions.CommittedIn(Section).Sum(x => x.RecordCount).ShouldBe(expected);
    }

    /// <summary>
    /// Parti 1'de (gruplar 2 ve 3) kapsam ihlali: parti 1 dinleyiciye hiç ulaşmaz ve satırları yoktur; parti 0
    /// kalıcıdır.
    /// </summary>
    private async Task ShouldHaveWrittenOnlyFirstPartitionAsync(List<BootstrapRootGroup> groups)
    {
        _partitions.Written.Where(x => x.SectionName == Orders).Select(x => x.PartitionIndex).ShouldBe(new[] { 0 });

        var stored = await ReadStoredAsync();
        stored.Orders.Select(o => o.Id).ShouldBe(RootIds(groups.Take(2)), ignoreOrder: true);
        stored.Payments.Count.ShouldBe(2 * PaymentsPerOrder);
        stored.Transfers.Count.ShouldBe(2 * TransfersPerOrder);

        var checkpoint = await GetOrdersCheckpointAsync();
        checkpoint.IsApplied.ShouldBeFalse();
        checkpoint.AppliedRecordCount.ShouldBe(BootstrapTestPackage.CountRecords(groups.Take(2)));
    }

    private static List<Guid> RootIds(IEnumerable<BootstrapRootGroup> groups) =>
        groups.Select(g => g.Row.Values["Id"].GetGuid()).ToList();

    private static List<BootstrapRow> AttachedRows<T>(BootstrapRootGroup group) =>
        group.Attached.Single(a => a.Type == typeof(T).FullName).Rows;

    private static void SetValue(BootstrapRow row, string property, object value) =>
        row.Values[property] = JsonSerializer.SerializeToElement(value);

    /// <summary>"OrderSequences" bölümünü verilen sayıda kökle, kök grup akışı olarak kurar.</summary>
    private async Task SeedSequencesAsync(int count)
    {
        var sequences = Enumerable.Range(0, count)
            .Select(_ => new OrderSequence(Guid.NewGuid(), _ouId, Guid.NewGuid(), DateTime.UtcNow.Date))
            .ToList();

        List<BootstrapRootGroup> groups = null!;
        await WithUnitOfWorkAsync(async () => groups = await BootstrapTestPackage.RootsAsync(ServiceProvider, sequences));

        _client.SetSection(Section, await BootstrapTestPackage.CompressAsync(groups), BootstrapTestPackage.CountRecords(groups));
        SetManifestScope();
    }

    /// <summary>
    /// <paramref name="count"/> sipariş şube olarak yazılır, bulutun <c>Orders</c> tanımıyla kök grup akışına
    /// çevrilir ve veritabanından silinir (olay kutusu dâhil). Gruplar akıştaki sırayla döner.
    /// </summary>
    private async Task<List<BootstrapRootGroup>> SeedOrdersAsync(int count)
    {
        await AsBranchAsync(async () =>
        {
            for (var i = 0; i < count; i++)
            {
                var order = new OrderEntity(_guidGenerator.Create(), _ouId, $"A-{i + 1}");

                // Aynı seçenek iki kez: owned çocukların konum anahtarıyla kopyasız taşındığı durum.
                var selection = NewSelection();
                order.AddLine(Guid.NewGuid(), 1m, 100m, 10m, selectedModifiers: new[] { selection, selection });

                var half = order.TotalAmount / 2;
                order.AddPayment(PaymentType.Cash, half, 0m, DateTime.UtcNow);
                order.AddPayment(PaymentType.Card, order.TotalAmount - half, 0m, DateTime.UtcNow);

                var transfer = new OrderOwnershipTransfer(
                    _guidGenerator.Create(), order.Id, _ouId, null, _ouId, 0, 1,
                    default, DateTime.UtcNow, null, "Test", null);

                await GetRequiredService<IRepository<OrderEntity, Guid>>().InsertAsync(order, autoSave: true);
                await GetRequiredService<IRepository<OrderOwnershipTransfer, Guid>>().InsertAsync(transfer, autoSave: true);
            }
        });

        _outboxRowsCapturedWhileSeeding = await CountAllAsync<SyncEventOutbox>();

        using var output = new MemoryStream();
        await WithUnitOfWorkAsync(() => _definitions.Find(Orders)!.ExportForPackageAsync(
            new BootstrapExportContext(Guid.NewGuid(), _boxId, null, _ouId, DateTime.UtcNow, null), output));

        var groups = new List<BootstrapRootGroup>();
        using (var input = new MemoryStream(output.ToArray()))
        {
            await foreach (var group in BootstrapRootGroupStream.ReadAsync(input, Orders))
            {
                groups.Add(group);
            }
        }

        groups.Count.ShouldBe(count);

        await DeleteOrderDataAsync();

        return groups;
    }

    private void SetOrdersSection(List<BootstrapRootGroup> groups, long? recordCount = null, int? chunkSize = null)
    {
        _client.SetSection(
            Orders,
            BootstrapTestPackage.CompressAsync(groups).GetAwaiter().GetResult(),
            recordCount ?? BootstrapTestPackage.CountRecords(groups),
            chunkSize);
        SetManifestScope();
    }

    /// <summary>Bölümler verilen sırayla uygulanır (kayıt defterindeki bölüm sırasının karşılığı).</summary>
    private void OrderSections(params string[] sectionNames)
    {
        for (var i = 0; i < sectionNames.Length; i++)
        {
            _client.Manifest.Sections.Single(x => x.Name == sectionNames[i]).Sequence = (i + 1) * 10;
        }
    }

    /// <summary>Her çağrı yeni bir paket kimliği verir: aynı içeriğin ikinci kurulumu yeni paket sayılır.</summary>
    private void SetManifestScope()
    {
        _client.Manifest.PackageId = Guid.NewGuid();
        _client.Manifest.BranchBoxId = _boxId;
        _client.Manifest.OrganizationUnitId = _ouId;
        _client.Manifest.TenantId = null;
        _client.Manifest.ProtocolVersion = BootstrapProtocol.Version;
        _client.Manifest.SchemaVersion = BootstrapSchemaVersion.Unknown;
    }

    /// <summary>
    /// Kutuda henüz hiç sipariş yokmuş gibi: sahiplik geçmişi (Restrict, önce), ödemeler, siparişler (owned
    /// çocuklar cascade) ve veri hazırlığının ürettiği olaylar silinir.
    /// </summary>
    private async Task DeleteOrderDataAsync()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var db = await BootstrapDbContextResolver.GetDbContextAsync(ServiceProvider, typeof(OrderEntity));
            await db.Set<OrderOwnershipTransfer>().IgnoreQueryFilters().ExecuteDeleteAsync();
            await db.Set<Payment>().IgnoreQueryFilters().ExecuteDeleteAsync();
            await db.Set<OrderEntity>().IgnoreQueryFilters().ExecuteDeleteAsync();

            var outbox = await BootstrapDbContextResolver.GetDbContextAsync(ServiceProvider, typeof(SyncEventOutbox));
            await outbox.Set<SyncEventOutbox>().IgnoreQueryFilters().ExecuteDeleteAsync();
        });
    }

    /// <summary>Kendi iş biriminde, filtreler kapalı okur: commit edilmiş olanı görür, başka kiracının satırı gizlenmez.</summary>
    private async Task<StoredOrders> ReadStoredAsync()
    {
        using var uow = _unitOfWorkManager.Begin(requiresNew: true, isTransactional: false);

        var db = await BootstrapDbContextResolver.GetDbContextAsync(ServiceProvider, typeof(OrderEntity));
        var stored = new StoredOrders(
            await db.Set<OrderEntity>().IgnoreQueryFilters().AsNoTracking().ToListAsync(),
            await db.Set<Payment>().IgnoreQueryFilters().AsNoTracking().ToListAsync(),
            await db.Set<OrderOwnershipTransfer>().IgnoreQueryFilters().AsNoTracking().ToListAsync());

        await uow.CompleteAsync();

        return stored;
    }

    private async Task<int> CountAllAsync<T>() where T : class
    {
        using var uow = _unitOfWorkManager.Begin(requiresNew: true, isTransactional: false);

        var db = await BootstrapDbContextResolver.GetDbContextAsync(ServiceProvider, typeof(T));
        var count = await db.Set<T>().IgnoreQueryFilters().CountAsync();

        await uow.CompleteAsync();

        return count;
    }

    /// <summary>Kutudaki siparişlerin numarasının başına iz ekler (numara şube içinde tekildir).</summary>
    private async Task MarkStoredOrdersAsync(string prefix)
    {
        using var uow = _unitOfWorkManager.Begin(requiresNew: true, isTransactional: false);

        var db = await BootstrapDbContextResolver.GetDbContextAsync(ServiceProvider, typeof(OrderEntity));
        await db.Set<OrderEntity>().IgnoreQueryFilters().ExecuteUpdateAsync(s => s.SetProperty(o => o.OrderNumber, o => prefix + o.OrderNumber));

        await uow.CompleteAsync();
    }

    /// <summary>
    /// Veri hazırlığı şube bağlamında yazılır: kutunun olay yakalayıcısı sipariş yazımında şube bağlamı ister.
    /// </summary>
    private async Task AsBranchAsync(Func<Task> action)
    {
        var currentOu = GetRequiredService<Restaurant.Shared.Data.ICurrentOrganizationUnit>();
        var previous = currentOu.Id;
        currentOu.Change(_ouId);

        try
        {
            await WithUnitOfWorkAsync(action);
        }
        finally
        {
            currentOu.Change(previous);
        }
    }

    private static OrderLineModifierSelection NewSelection() =>
        (OrderLineModifierSelection)Activator.CreateInstance(
            typeof(OrderLineModifierSelection),
            BindingFlags.Instance | BindingFlags.NonPublic,
            binder: null,
            args: new object[] { Guid.NewGuid(), Guid.NewGuid(), "Ekstra peynir", 5m },
            culture: null)!;

    /// <summary>Kutudaki sipariş verisinin bir anlık görüntüsü.</summary>
    private sealed record StoredOrders(List<OrderEntity> Orders, List<Payment> Payments, List<OrderOwnershipTransfer> Transfers)
    {
        public int Lines => Orders.Sum(o => o.Lines.Count);

        public int Selections => Orders.Sum(o => o.Lines.Sum(l => l.SelectedModifiers.Count));

        /// <summary>Paketin yazdığı tabloların satır sayıları (owned tablolar dâhil).</summary>
        public int[] RowCounts() => new[] { Orders.Count, Lines, Selections, Payments.Count, Transfers.Count };
    }
}
