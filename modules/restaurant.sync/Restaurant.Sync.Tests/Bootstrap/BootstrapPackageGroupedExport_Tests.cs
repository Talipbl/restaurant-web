using Restaurant.Order;
using Restaurant.Order.Entities;
using Restaurant.Shared.Entities;
using Restaurant.Shared.Enums;
using Restaurant.Sync.Bootstrap;
using Restaurant.Sync.Bootstrap.Payloads;
using Shouldly;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using Volo.Abp.Data;
using Volo.Abp.Domain.Repositories;
using Volo.Abp.Guids;
using Volo.Abp.MultiTenancy;
using Xunit;
using OrderEntity = Restaurant.Order.Entities.Order;

namespace Restaurant.Sync.Tests.Bootstrap;

/// <summary>
/// Bölümün başlangıç paketi biçimi: kök grup akışı.
///
/// <para>
/// Kutu partiyi bu akıştan keser; bir kökün bağlı kayıtları başka gruba düşerse kutuda iki partiye
/// bölünür. Kapsam testleri gruplu akışta yeniden koşulur: üretimde global filtreler kapalıdır ve
/// komşu şube/kiracı satırını dışarıda tutan tek şey kümenin açık filtresidir (P0). Testler kiracı
/// filtresini de kapatır ki kanıt yalnız o açık filtreye dayansın.
/// </para>
/// </summary>
public class BootstrapPackageGroupedExport_Tests : SyncIntegrationTestBase
{
    private readonly BootstrapExportDefinitions _definitions;
    private readonly IGuidGenerator _guidGenerator;
    private readonly ICurrentTenant _currentTenant;
    private readonly IDataFilter _dataFilter;

    private readonly Guid _tenant = Guid.NewGuid();
    private readonly Guid _otherTenant = Guid.NewGuid();
    private readonly Guid _mine = Guid.NewGuid();
    private readonly Guid _neighbour = Guid.NewGuid();

    public BootstrapPackageGroupedExport_Tests()
    {
        _definitions = GetRequiredService<BootstrapExportDefinitions>();
        _guidGenerator = GetRequiredService<IGuidGenerator>();
        _currentTenant = GetRequiredService<ICurrentTenant>();
        _dataFilter = GetRequiredService<IDataFilter>();
    }

    /* ========================================
     * GRUPLAMA
     * ======================================== */

    [Fact]
    public async Task Should_Put_Payments_And_Transfers_In_The_Group_Of_Their_Order()
    {
        var first = await SeedOrderAsync(_tenant, _mine, "A-1");
        var second = await SeedOrderAsync(_tenant, _mine, "A-2");

        var (groups, _) = await ExportGroupsAsync("Orders");

        groups.Select(g => g.Row.Values["Id"].GetGuid()).OrderBy(x => x)
            .ShouldBe(new[] { first.Id, second.Id }.OrderBy(x => x));

        foreach (var group in groups)
        {
            var orderId = group.Row.Values["Id"].GetGuid();

            group.Type.ShouldBe(typeof(OrderEntity).FullName);
            group.Attached.Select(a => (a.Type, a.LinkProperty)).ShouldBe(new[]
            {
                (typeof(Payment).FullName!, nameof(Payment.OrderId)),
                (typeof(OrderOwnershipTransfer).FullName!, nameof(OrderOwnershipTransfer.OrderId))
            });
            group.Attached.SelectMany(a => a.Rows).ShouldAllBe(r => r.Values["OrderId"].GetGuid() == orderId);
            group.Attached.Sum(a => a.Rows.Count).ShouldBe(2);

            // Satırlar ve seçili modifiyeler owned: kökün içinde gelir, bağlı küme değildir.
            group.Row.Owned["Lines"].Single().Owned["SelectedModifiers"].Count.ShouldBe(1);
        }
    }

    [Fact]
    public async Task Should_Return_Roots_Plus_Attached_Rows_As_Record_Count()
    {
        await SeedOrderAsync(_tenant, _mine, "A-1");
        await SeedOrderAsync(_tenant, _mine, "A-2");

        var (groups, recordCount) = await ExportGroupsAsync("Orders");
        var listPayload = await ExportListAsync("Orders");

        // İki sipariş + iki ödeme + iki sahiplik kaydı; owned satırlar sayılmaz.
        recordCount.ShouldBe(6);
        groups.Sum(g => g.CountRecords()).ShouldBe(recordCount);
        listPayload.RecordCount.ShouldBe(recordCount);
    }

    [Fact]
    public async Task Should_Produce_Same_Bytes_When_Section_Is_Exported_Twice()
    {
        await SeedOrderAsync(_tenant, _mine, "A-1");
        await SeedOrderAsync(_tenant, _mine, "A-2");
        await SeedOrderAsync(_tenant, _mine, "A-3");

        var first = await ExportBytesAsync(_definitions.Find("Orders")!);
        var second = await ExportBytesAsync(_definitions.Find("Orders")!);

        first.Length.ShouldBeGreaterThan(0);
        second.ShouldBe(first);
    }

    [Fact]
    public async Task Should_Stop_Export_When_An_Attached_Row_Has_No_Root_In_The_Section()
    {
        await SeedOrderAsync(_tenant, _mine, "A-1");

        // Kökler hiç seçilmiyor, ödemeler kendi başına seçiliyor: ödemenin grubu yok.
        var exporter = new DefinitionSectionExporter(
            "Orders",
            new IBootstrapEntitySet[]
            {
                new BootstrapEntitySet<OrderEntity>((q, _) => q.Where(x => false)),
                new BootstrapEntitySet<Payment>((q, c) => q.Where(x => x.TenantId == c.TenantId))
                    .AttachedTo<OrderEntity>(nameof(Payment.OrderId))
            },
            ServiceProvider,
            _dataFilter);

        await Should.ThrowAsync<InvalidOperationException>(() => ExportBytesAsync(exporter));
    }

    /// <summary>
    /// Kutu partideki tipleri FK sırasıyla yazar ama bölümün ilk partisi, akışın başındaki tiplerden
    /// oluşur: FK verilen kök tipi akışta önce gelmezse bağımlısı ondan önceki partiye düşer.
    /// </summary>
    [Fact]
    public async Task Should_Write_Root_Types_In_Foreign_Key_Order_Regardless_Of_Declaration_Order()
    {
        await SeedOrderAsync(_tenant, _mine, "A-1");

        var exporter = new DefinitionSectionExporter(
            "Orders",
            new IBootstrapEntitySet[]
            {
                new BootstrapEntitySet<OrderOwnershipTransfer>((q, c) => q.Where(x => x.OrganizationUnitId == c.OrganizationUnitId)),
                new BootstrapEntitySet<OrderEntity>((q, c) => q.Where(x => x.OrganizationUnitId == c.OrganizationUnitId))
            },
            ServiceProvider,
            _dataFilter);

        var groups = await ReadGroupsAsync(await ExportBytesAsync(exporter));

        groups.Select(g => g.Type).ShouldBe(new[]
        {
            typeof(OrderEntity).FullName!,
            typeof(OrderOwnershipTransfer).FullName!
        });
    }

    /* ========================================
     * KAPSAM (P0)
     * ======================================== */

    [Fact]
    public async Task Should_Leave_Out_Neighbour_Branch_And_Other_Tenant_Orders_In_Grouped_Stream()
    {
        var mine = await SeedOrderAsync(_tenant, _mine, "A-1");
        var neighbours = await SeedOrderAsync(_tenant, _neighbour, "B-1");
        var otherTenants = await SeedOrderAsync(_otherTenant, _mine, "C-1");

        var bytes = await ExportBytesAsync(_definitions.Find("Orders")!);
        var groups = await ReadGroupsAsync(bytes);
        var text = Encoding.UTF8.GetString(bytes);

        groups.Select(g => g.Row.Values["Id"].GetGuid()).ShouldBe(new[] { mine.Id });
        groups.SelectMany(AllRows).ShouldAllBe(r => r.Values["TenantId"].GetGuid() == _tenant);

        text.ShouldNotContain(neighbours.Id.ToString());
        text.ShouldNotContain(_neighbour.ToString());
        text.ShouldNotContain(otherTenants.Id.ToString());
        text.ShouldNotContain(_otherTenant.ToString());
    }

    [Fact]
    public async Task Should_Leave_Out_Neighbour_Branch_And_Other_Tenant_Cash_Sessions_In_Grouped_Stream()
    {
        var mine = await SeedCashSessionAsync(_tenant, _mine);
        var neighbours = await SeedCashSessionAsync(_tenant, _neighbour);
        var otherTenants = await SeedCashSessionAsync(_otherTenant, _mine);

        var bytes = await ExportBytesAsync(_definitions.Find("CashSessions")!);
        var groups = await ReadGroupsAsync(bytes);
        var text = Encoding.UTF8.GetString(bytes);

        var group = groups.ShouldHaveSingleItem();
        group.Row.Values["Id"].GetGuid().ShouldBe(mine.Session);

        var movements = group.Attached.ShouldHaveSingleItem();
        movements.Type.ShouldBe(typeof(CashMovement).FullName);
        movements.LinkProperty.ShouldBe(nameof(CashMovement.CashSessionId));
        movements.Rows.Single().Values["Id"].GetGuid().ShouldBe(mine.Movement);

        text.ShouldNotContain(neighbours.Session.ToString());
        text.ShouldNotContain(neighbours.Movement.ToString());
        text.ShouldNotContain(_neighbour.ToString());
        text.ShouldNotContain(otherTenants.Session.ToString());
        text.ShouldNotContain(otherTenants.Movement.ToString());
        text.ShouldNotContain(_otherTenant.ToString());
    }

    /* ========================================
     * YARDIMCILAR
     * ======================================== */

    private BootstrapExportContext Context() =>
        new(Guid.NewGuid(), Guid.NewGuid(), _tenant, _mine, DateTime.UtcNow, null);

    private async Task<(List<BootstrapRootGroup> Groups, long RecordCount)> ExportGroupsAsync(string sectionName)
    {
        long recordCount = 0;
        var bytes = await ExportBytesAsync(_definitions.Find(sectionName)!, count => recordCount = count);

        return (await ReadGroupsAsync(bytes), recordCount);
    }

    private async Task<byte[]> ExportBytesAsync(IBootstrapSectionExporter exporter, Action<long>? onCount = null)
    {
        using var output = new MemoryStream();

        await AsTenantWithoutTenantFilterAsync(async () =>
        {
            var count = await exporter.ExportForPackageAsync(Context(), output);
            onCount?.Invoke(count);
        });

        return output.ToArray();
    }

    private async Task<BootstrapSectionPayload> ExportListAsync(string sectionName)
    {
        BootstrapSectionPayload payload = null!;

        await AsTenantWithoutTenantFilterAsync(async () => payload = await _definitions.Find(sectionName)!.ExportAsync(Context()));

        return payload;
    }

    private async Task AsTenantWithoutTenantFilterAsync(Func<Task> action)
    {
        using (_currentTenant.Change(_tenant))
        using (_dataFilter.Disable<IMultiTenant>())
        {
            await WithUnitOfWorkAsync(action);
        }
    }

    private static async Task<List<BootstrapRootGroup>> ReadGroupsAsync(byte[] bytes)
    {
        using var stream = new MemoryStream(bytes);
        var groups = new List<BootstrapRootGroup>();

        await foreach (var group in BootstrapRootGroupStream.ReadAsync(stream, "test"))
        {
            groups.Add(group);
        }

        return groups;
    }

    private static IEnumerable<BootstrapRow> AllRows(BootstrapRootGroup group) =>
        new[] { group.Row }.Concat(group.Attached.SelectMany(a => a.Rows));

    private async Task<OrderEntity> SeedOrderAsync(Guid tenantId, Guid organizationUnitId, string number)
    {
        OrderEntity order = null!;

        await SeedAsync(tenantId, organizationUnitId, async () =>
        {
            order = new OrderEntity(_guidGenerator.Create(), organizationUnitId, number) { TenantId = tenantId };
            order.AddLine(Guid.NewGuid(), 1m, 100m, 10m, selectedModifiers: new[] { NewSelection() });
            order.AddPayment(PaymentType.Cash, order.TotalAmount, 0m, DateTime.UtcNow);

            var transfer = new OrderOwnershipTransfer(
                _guidGenerator.Create(), order.Id, organizationUnitId, null, organizationUnitId, 0, 1,
                default, DateTime.UtcNow, null, "Test", null) { TenantId = tenantId };

            await GetRequiredService<IRepository<OrderEntity, Guid>>().InsertAsync(order, autoSave: true);
            await GetRequiredService<IRepository<OrderOwnershipTransfer, Guid>>().InsertAsync(transfer, autoSave: true);
        });

        return order;
    }

    private async Task<(Guid Session, Guid Movement)> SeedCashSessionAsync(Guid tenantId, Guid organizationUnitId)
    {
        var sessionId = _guidGenerator.Create();
        var movementId = _guidGenerator.Create();

        await SeedAsync(tenantId, organizationUnitId, async () =>
        {
            var userId = Guid.NewGuid();

            await GetRequiredService<IRepository<CashSession, Guid>>().InsertAsync(
                new CashSession(sessionId, organizationUnitId, userId, 100m, DateTime.UtcNow, userId), autoSave: true);
            await GetRequiredService<IRepository<CashMovement, Guid>>().InsertAsync(
                new CashMovement(movementId, organizationUnitId, sessionId, CashMovementType.ExpensePayment, 10m, "Test"),
                autoSave: true);
        });

        return (sessionId, movementId);
    }

    /// <summary>
    /// Veri hazırlığı bulut verisi olarak, kaydın kiracısı ve şubesi bağlamında yazılır: ABP kiracıyı
    /// entity kurucusunda alır, kutunun olay yakalayıcısı ise şube bağlamı ister.
    /// </summary>
    private async Task SeedAsync(Guid tenantId, Guid organizationUnitId, Func<Task> action)
    {
        var currentOu = GetRequiredService<Restaurant.Shared.Data.ICurrentOrganizationUnit>();
        var previous = currentOu.Id;

        using (AsCloudWrite())
        using (_currentTenant.Change(tenantId))
        {
            currentOu.Change(organizationUnitId);

            try
            {
                await WithUnitOfWorkAsync(action);
            }
            finally
            {
                currentOu.Change(previous);
            }
        }
    }

    private static OrderLineModifierSelection NewSelection() =>
        (OrderLineModifierSelection)Activator.CreateInstance(
            typeof(OrderLineModifierSelection),
            System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic,
            binder: null,
            args: new object[] { Guid.NewGuid(), Guid.NewGuid(), "Ekstra peynir", 5m },
            culture: null)!;
}
