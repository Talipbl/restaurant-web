using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Restaurant.Devices.Services;
using Restaurant.Order;
using Restaurant.Order.Entities;
using Restaurant.Sync.Bootstrap;
using Restaurant.Sync.Dtos;
using Restaurant.Sync.Entities;
using Shouldly;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using Volo.Abp.BlobStoring;
using Volo.Abp.Domain.Repositories;
using Volo.Abp.Guids;
using Xunit;
using OrderEntity = Restaurant.Order.Entities.Order;

namespace Restaurant.Sync.Tests.Bootstrap;

/// <summary>
/// Uçtan uca: bulutun paket üreticisi gerçek bir paket (sözleşme 2, kök grup akışı) üretir, kutu aynı paketi
/// partilerle uygular.
///
/// <para>
/// Bulut ile kutu aynı test veritabanını paylaşır. Paket üretildikten sonra siparişler veritabanından silinir
/// (kutuda henüz sipariş yok); sahte istemci bulutun manifestini ve blob'lardaki chunk'ları olduğu gibi sunar.
/// Siparişler satırları, seçili modifiyeleri, ödemeleri ve sahiplik geçmişiyle, kimlikleri korunarak geri
/// gelmelidir. Komşu şubenin siparişi pakete girmediği için geri gelmez (P0).
/// </para>
/// </summary>
public class BootstrapPackageRoundTrip_Tests : SyncIntegrationTestBase
{
    private const string Orders = "Orders";

    private readonly BranchBootstrapPackageBuilder _builder;
    private readonly BranchBoxManager _boxManager;
    private readonly BootstrapImportService _service;
    private readonly FakeBootstrapClient _client;
    private readonly RecordingBootstrapPartitionListener _partitions;
    private readonly BootstrapSyncOptions _options;
    private readonly IRepository<BranchBootstrapPackage, Guid> _packageRepository;
    private readonly IBlobContainer<BootstrapPackageContainer> _blobContainer;
    private readonly IGuidGenerator _guidGenerator;

    private readonly Guid _ouId = Guid.NewGuid();
    private readonly Guid _neighbourOuId = Guid.NewGuid();

    public BootstrapPackageRoundTrip_Tests()
    {
        _builder = GetRequiredService<BranchBootstrapPackageBuilder>();
        _boxManager = GetRequiredService<BranchBoxManager>();
        _service = GetRequiredService<BootstrapImportService>();
        _client = GetRequiredService<FakeBootstrapClient>();
        _partitions = GetRequiredService<RecordingBootstrapPartitionListener>();
        _options = GetRequiredService<IOptions<BootstrapSyncOptions>>().Value;
        _packageRepository = GetRequiredService<IRepository<BranchBootstrapPackage, Guid>>();
        _blobContainer = GetRequiredService<IBlobContainer<BootstrapPackageContainer>>();
        _guidGenerator = GetRequiredService<IGuidGenerator>();

        _client.Reset();
        _partitions.Reset();
        _options.PartitionSize = null;
    }

    [Fact]
    public async Task Should_Restore_Orders_With_Their_Dependents_When_Cloud_Package_Is_Applied_In_Partitions()
    {
        var boxId = await CreateEnrolledBoxAsync();

        var mine = new List<OrderEntity>();
        for (var i = 1; i <= 5; i++)
        {
            mine.Add(await SeedClosedOrderAsync(_ouId, $"A-{i}"));
        }

        var neighbour = await SeedClosedOrderAsync(_neighbourOuId, "B-1");
        var lineIds = mine.ToDictionary(o => o.Id, o => o.Lines.Select(l => l.Id).OrderBy(x => x).ToList());

        BranchBootstrapManifestDto manifest = null!;
        await WithUnitOfWorkAsync(async () =>
        {
            var package = await _builder.BuildAsync(boxId);
            manifest = BootstrapManifestMapper.Map(await _packageRepository.GetAsync(package.Id));
        });

        manifest.ProtocolVersion.ShouldBe(BootstrapProtocol.Version);
        manifest.Sections.Single(x => x.Name == Orders).RecordCount.ShouldBe(5 * (1 + 2 + 1));

        await DeleteOrderDataAsync();

        _client.ServePackage(manifest, (packageId, section, index) =>
            _blobContainer.GetAllBytesAsync(BranchBootstrapPackageBuilder.BlobNameFor(packageId, section, index)));
        _options.PartitionSize = "2";

        BootstrapRun run = null!;
        await WithUnitOfWorkAsync(async () => run = await _service.RunAsync(boxId, null, _ouId));

        run.Status.ShouldBe(BootstrapRunStatus.Completed);
        _partitions.CommittedIn(Orders).Select(x => x.RootCount).ShouldBe(new[] { 2, 2, 1 });
        run.Checkpoints.Single(x => x.SectionName == Orders).AppliedRecordCount.ShouldBe(5 * (1 + 2 + 1));

        await WithUnitOfWorkAsync(async () =>
        {
            var db = await BootstrapDbContextResolver.GetDbContextAsync(ServiceProvider, typeof(OrderEntity));
            var orders = await db.Set<OrderEntity>().IgnoreQueryFilters().AsNoTracking().ToListAsync();
            var payments = await db.Set<Payment>().IgnoreQueryFilters().AsNoTracking().ToListAsync();
            var transfers = await db.Set<OrderOwnershipTransfer>().IgnoreQueryFilters().AsNoTracking().ToListAsync();

            orders.Select(o => o.Id).ShouldBe(mine.Select(o => o.Id), ignoreOrder: true);
            orders.ShouldNotContain(o => o.Id == neighbour.Id);

            foreach (var order in orders)
            {
                order.Status.ShouldBe(OrderStatus.Closed);
                order.Lines.Select(l => l.Id).OrderBy(x => x).ShouldBe(lineIds[order.Id]);
                order.Lines.Single().SelectedModifiers.Count.ShouldBe(2);
                payments.Count(p => p.OrderId == order.Id).ShouldBe(2);
                transfers.Count(t => t.OrderId == order.Id).ShouldBe(1);
            }

            payments.Count.ShouldBe(10);
            transfers.Count.ShouldBe(5);
        });
    }

    /* ========================================
     * YARDIMCILAR
     * ======================================== */

    private async Task<Guid> CreateEnrolledBoxAsync()
    {
        Guid boxId = default;

        await WithUnitOfWorkAsync(async () =>
        {
            var box = await _boxManager.CreateAsync(_ouId, "Kutu");
            var token = await _boxManager.IssueEnrollmentTokenAsync(box.Id);
            await _boxManager.EnrollAsync(box.Id, token);
            boxId = box.Id;
        });

        // Paket üretimi kiracı onayı olmadan çalışmaz.
        await ApproveCutoverAsync(_ouId, boxId);

        return boxId;
    }

    /// <summary>
    /// Kapalı sipariş (açık sipariş geçişi durdurur): satır, aynı seçenek iki kez seçili modifiye, iki ödeme,
    /// sahiplik geçmişi. Bulut verisi olarak, siparişin şubesi bağlamında yazılır.
    /// </summary>
    private async Task<OrderEntity> SeedClosedOrderAsync(Guid organizationUnitId, string number)
    {
        OrderEntity order = null!;
        var currentOu = GetRequiredService<Restaurant.Shared.Data.ICurrentOrganizationUnit>();
        var previous = currentOu.Id;

        using (AsCloudWrite())
        {
            currentOu.Change(organizationUnitId);

            try
            {
                await WithUnitOfWorkAsync(async () =>
                {
                    order = new OrderEntity(_guidGenerator.Create(), organizationUnitId, number);

                    var selection = NewSelection();
                    order.AddLine(Guid.NewGuid(), 1m, 100m, 10m, selectedModifiers: new[] { selection, selection });
                    order.DeliverLinesDirectly(order.Lines.ToList(), DateTime.UtcNow);

                    var half = order.TotalAmount / 2;
                    order.AddPayment(PaymentType.Cash, half, 0m, DateTime.UtcNow);
                    order.AddPayment(PaymentType.Card, order.TotalAmount - half, 0m, DateTime.UtcNow);
                    order.Close(DateTime.UtcNow);

                    var transfer = new OrderOwnershipTransfer(
                        _guidGenerator.Create(), order.Id, organizationUnitId, null, organizationUnitId, 0, 1,
                        default, DateTime.UtcNow, null, "Test", null);

                    await GetRequiredService<IRepository<OrderEntity, Guid>>().InsertAsync(order, autoSave: true);
                    await GetRequiredService<IRepository<OrderOwnershipTransfer, Guid>>().InsertAsync(transfer, autoSave: true);
                });
            }
            finally
            {
                currentOu.Change(previous);
            }
        }

        return order;
    }

    /// <summary>Kutuda henüz hiç sipariş yokmuş gibi: sahiplik geçmişi (Restrict, önce), ödemeler, siparişler.</summary>
    private async Task DeleteOrderDataAsync()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var db = await BootstrapDbContextResolver.GetDbContextAsync(ServiceProvider, typeof(OrderEntity));
            await db.Set<OrderOwnershipTransfer>().IgnoreQueryFilters().ExecuteDeleteAsync();
            await db.Set<Payment>().IgnoreQueryFilters().ExecuteDeleteAsync();
            await db.Set<OrderEntity>().IgnoreQueryFilters().ExecuteDeleteAsync();

            (await db.Set<OrderEntity>().IgnoreQueryFilters().CountAsync()).ShouldBe(0);
        });
    }

    private static OrderLineModifierSelection NewSelection() =>
        (OrderLineModifierSelection)Activator.CreateInstance(
            typeof(OrderLineModifierSelection),
            BindingFlags.Instance | BindingFlags.NonPublic,
            binder: null,
            args: new object[] { Guid.NewGuid(), Guid.NewGuid(), "Ekstra peynir", 5m },
            culture: null)!;
}
