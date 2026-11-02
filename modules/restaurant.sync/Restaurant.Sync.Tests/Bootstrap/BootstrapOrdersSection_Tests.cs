using Microsoft.EntityFrameworkCore;
using Restaurant.Order.Entities;
using Restaurant.Order;
using Restaurant.Shared.Sync;
using Restaurant.Sync.Bootstrap;
using Restaurant.Sync.Bootstrap.Payloads;
using Shouldly;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Text.Json;
using System.Threading.Tasks;
using Volo.Abp.Domain.Repositories;
using Volo.Abp.Guids;
using Xunit;
using OrderEntity = Restaurant.Order.Entities.Order;

namespace Restaurant.Sync.Tests.Bootstrap;

/// <summary>
/// Orders bölümü: kapsam, FK kapanışı ve satır kimliklerinin korunması.
///
/// <para>
/// <b>SQLite neyi kanıtlamaz:</b> SQLite açıkça verilen integer anahtarı <c>IDENTITY_INSERT</c>
/// olmadan kabul eder. Buradaki gidiş-dönüş testi, kimliğin paketten kutuya DEĞERİYLE taşındığını
/// kanıtlar; SQL Server'daki <c>SET IDENTITY_INSERT</c> + reseed yolu ise yalnız SQL Server'da
/// çalışır (bkz. <see cref="BootstrapIdentityInsert"/>). Onun yerine buradaki mimari test, her kök
/// tipin ağacında en fazla BİR identity tablosu olduğunu zorlar — SQL Server kısıtının sebebi.
/// </para>
/// </summary>
public class BootstrapOrdersSection_Tests : SyncIntegrationTestBase
{
    private readonly BootstrapExportDefinitions _definitions;
    private readonly RowSectionImporter _importer;
    private readonly IGuidGenerator _guidGenerator;

    private readonly Guid _mine = Guid.NewGuid();
    private readonly Guid _neighbour = Guid.NewGuid();

    public BootstrapOrdersSection_Tests()
    {
        _definitions = GetRequiredService<BootstrapExportDefinitions>();
        _importer = GetRequiredService<RowSectionImporter>();
        _guidGenerator = GetRequiredService<IGuidGenerator>();
    }

    /* ========================================
     * KAPSAM ve FK KAPANIŞI
     * ======================================== */

    [Fact]
    public async Task Orders_section_should_carry_this_branch_orders_with_their_payments_and_transfers()
    {
        var mine = await SeedOrderAsync(_mine, "A-1");
        var neighbours = await SeedOrderAsync(_neighbour, "B-1");

        var content = await ExportAsync();

        IdsOf<OrderEntity>(content).ShouldBe(new[] { mine.Id });
        PaymentOrderIdsOf(content).ShouldBe(new[] { mine.Id });
        TransferOrderIdsOf(content).ShouldBe(new[] { mine.Id });

        // Satırlar ve seçili modifiyeler kökle birlikte gider.
        var line = content.Entities[typeof(OrderEntity).FullName!].Single().Owned["Lines"].Single();
        line.Owned["SelectedModifiers"].Count.ShouldBe(2);

        neighbours.Id.ShouldNotBe(mine.Id);
    }

    /// <summary>
    /// Ödeme ve sahiplik geçmişi siparişe gerçek FK. Pencere dışında kalan siparişin ödemesi
    /// kendi tarihiyle pencere içinde olsa bile GİTMEMELİ — gitseydi kutuda FK ihlali olurdu.
    /// </summary>
    [Fact]
    public async Task Payments_of_an_order_outside_the_window_must_not_travel()
    {
        var recent = await SeedOrderAsync(_mine, "A-NEW");
        var old = await SeedOrderAsync(_mine, "A-OLD");

        await SeedAsBranchAsync(_mine, async () =>
        {
            var db = await BootstrapDbContextResolver.GetDbContextAsync(ServiceProvider, typeof(OrderEntity));
            var entity = await db.Set<OrderEntity>().SingleAsync(x => x.Id == old.Id);
            db.Entry(entity).Property(nameof(OrderEntity.CreationTime)).CurrentValue = DateTime.UtcNow.AddYears(-2);
            await db.SaveChangesAsync();
        });

        var content = await ExportAsync(cutoff: DateTime.UtcNow.AddMonths(-12));

        IdsOf<OrderEntity>(content).ShouldBe(new[] { recent.Id });
        PaymentOrderIdsOf(content).ShouldBe(new[] { recent.Id });
        TransferOrderIdsOf(content).ShouldBe(new[] { recent.Id });
    }

    /* ========================================
     * KİMLİK KORUNUMU
     * ======================================== */

    /// <summary>
    /// Satırın int kimliği DEĞERİYLE gelmeli: StockTransaction.OrderLineId ve replay'in satır
    /// eşlemesi (lineMap) ona başvuruyor. Satırlar silinip yeniden yazılıyor; kimlik korunmasaydı
    /// otomatik artan sayaç yeni (daha büyük) değerler verirdi.
    /// </summary>
    [Fact]
    public async Task Import_should_preserve_order_line_ids_and_modifier_selections()
    {
        var order = await SeedOrderAsync(_mine, "A-ID");
        var originalLineIds = order.Lines.Select(l => l.Id).ToList();
        originalLineIds.ShouldAllBe(id => id > 0);

        var payload = await ExportPayloadAsync();

        await DeleteOrdersAsync();
        await ImportAsync(payload);

        await WithUnitOfWorkAsync(async () =>
        {
            var stored = await GetRequiredService<IRepository<OrderEntity, Guid>>().GetAsync(order.Id);

            stored.Lines.Select(l => l.Id).ShouldBe(originalLineIds);

            var selections = stored.Lines.Single().SelectedModifiers.OrderBy(s => s.Position).ToList();
            selections.Select(s => s.Position).ShouldBe(new[] { 0, 1 });
            selections.Select(s => s.Name).ShouldBe(new[] { "Ekstra peynir", "Ekstra peynir" });

            var db = await BootstrapDbContextResolver.GetDbContextAsync(ServiceProvider, typeof(Payment));
            (await db.Set<Payment>().CountAsync(p => p.OrderId == order.Id)).ShouldBe(1);
            (await db.Set<OrderOwnershipTransfer>().CountAsync(t => t.OrderId == order.Id)).ShouldBe(1);
        });
    }

    /// <summary>
    /// Aynı paketin ikinci uygulaması: owned satırlar AYNI kimliklerle yenilenir, kopya oluşmaz.
    /// </summary>
    [Fact]
    public async Task Importing_the_same_orders_twice_should_not_duplicate_lines()
    {
        var order = await SeedOrderAsync(_mine, "A-TWICE");
        var payload = await ExportPayloadAsync();

        await DeleteOrdersAsync();
        await ImportAsync(payload);
        await ImportAsync(payload);

        await WithUnitOfWorkAsync(async () =>
        {
            var stored = await GetRequiredService<IRepository<OrderEntity, Guid>>().GetAsync(order.Id);
            stored.Lines.Count.ShouldBe(1);
            stored.Lines.Single().SelectedModifiers.Count.ShouldBe(2);

            var db = await BootstrapDbContextResolver.GetDbContextAsync(ServiceProvider, typeof(Payment));
            (await db.Set<Payment>().CountAsync(p => p.OrderId == order.Id)).ShouldBe(1);
        });
    }

    /// <summary>
    /// SQL Server bir oturumda yalnız BİR tabloda IDENTITY_INSERT açık tutar. Kutuya giden her kök
    /// tipin (owned çocuklarıyla) en fazla bir identity tablosu olmalı; ikinci bir identity
    /// eklenirse bu test onu SQL Server'a gitmeden yakalar.
    /// </summary>
    [Fact]
    public async Task Every_transferred_root_must_have_at_most_one_identity_table()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var violations = new List<string>();

            foreach (var type in _definitions.SectionNames.SelectMany(_definitions.TypesOf).Distinct())
            {
                var db = await BootstrapDbContextResolver.GetDbContextAsync(ServiceProvider, type);
                var tables = BootstrapIdentityInsert.FindIdentityTables(db.Model.FindEntityType(type)!);

                if (tables.Count > 1)
                {
                    violations.Add($"{type.Name}: {string.Join(", ", tables)}");
                }
            }

            violations.ShouldBeEmpty();
        });
    }

    [Fact]
    public async Task Order_identity_table_should_be_order_lines_only()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var db = await BootstrapDbContextResolver.GetDbContextAsync(ServiceProvider, typeof(OrderEntity));
            var tables = BootstrapIdentityInsert.FindIdentityTables(db.Model.FindEntityType(typeof(OrderEntity))!);

            tables.Count.ShouldBe(1);
            tables[0].ShouldEndWith("OrderLines]");
        });
    }

    /* ========================================
     * YARDIMCILAR
     * ======================================== */

    private async Task<OrderEntity> SeedOrderAsync(Guid organizationUnitId, string number)
    {
        var order = new OrderEntity(_guidGenerator.Create(), organizationUnitId, number);

        // Aynı seçenek iki kez: Position'ın eşitliğe dâhil olduğu, kopyaların kaybolmadığı durum.
        var selection = NewSelection();
        order.AddLine(Guid.NewGuid(), 1m, 100m, 10m, selectedModifiers: new[] { selection, selection });
        order.AddPayment(PaymentType.Cash, order.TotalAmount, 0m, DateTime.UtcNow);

        var transfer = new OrderOwnershipTransfer(
            _guidGenerator.Create(), order.Id, organizationUnitId, null, organizationUnitId, 0, 1,
            default, DateTime.UtcNow, null, "Test", null);

        await SeedAsBranchAsync(organizationUnitId, async () =>
        {
            await GetRequiredService<IRepository<OrderEntity, Guid>>().InsertAsync(order, autoSave: true);
            await GetRequiredService<IRepository<OrderOwnershipTransfer, Guid>>().InsertAsync(transfer, autoSave: true);
        });

        return order;
    }

    /// <summary>
    /// Veri hazırlığı şube bağlamında yazılır: test host'u kutunun olay yakalayıcısını da yükler ve
    /// yakalayıcı sipariş yazımında şube bağlamı ister. Dışa ve içe aktarma bu bağlamın dışında çalışır.
    /// </summary>
    private async Task SeedAsBranchAsync(Guid organizationUnitId, Func<Task> action)
    {
        var currentOu = GetRequiredService<Restaurant.Shared.Data.ICurrentOrganizationUnit>();
        var previous = currentOu.Id;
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

    private static OrderLineModifierSelection NewSelection() =>
        (OrderLineModifierSelection)Activator.CreateInstance(
            typeof(OrderLineModifierSelection),
            BindingFlags.Instance | BindingFlags.NonPublic,
            binder: null,
            args: new object[] { Guid.NewGuid(), Guid.NewGuid(), "Ekstra peynir", 5m },
            culture: null)!;

    /// <summary>
    /// Kutuda henüz hiç sipariş yokmuş gibi: kökler, owned çocuklar (cascade), ödemeler (cascade)
    /// ve sahiplik geçmişi (Restrict — önce silinir) fiziksel olarak silinir.
    /// </summary>
    private async Task DeleteOrdersAsync()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var db = await BootstrapDbContextResolver.GetDbContextAsync(ServiceProvider, typeof(OrderEntity));
            await db.Set<OrderOwnershipTransfer>().IgnoreQueryFilters().ExecuteDeleteAsync();
            await db.Set<Payment>().IgnoreQueryFilters().ExecuteDeleteAsync();
            await db.Set<OrderEntity>().IgnoreQueryFilters().ExecuteDeleteAsync();
        });
    }

    /// <summary>Kutudaki içe aktarma servisi gibi: içe aktarma kapsamında, olay yakalanmadan.</summary>
    private async Task ImportAsync(BootstrapSectionPayload payload)
    {
        using var import = BootstrapImportScope.Begin();
        await WithUnitOfWorkAsync(() => _importer.ImportAsync(
            "Orders",
            new BootstrapImportContext(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), null, _mine),
            payload.Content));
    }

    private async Task<BootstrapSectionPayload> ExportPayloadAsync(DateTime? cutoff = null)
    {
        BootstrapSectionPayload payload = null!;

        await WithUnitOfWorkAsync(async () =>
            payload = await _definitions.Find("Orders")!.ExportAsync(
                new BootstrapExportContext(Guid.NewGuid(), Guid.NewGuid(), null, _mine, DateTime.UtcNow, cutoff)));

        return payload;
    }

    private async Task<BootstrapSectionContent> ExportAsync(DateTime? cutoff = null) =>
        JsonSerializer.Deserialize<BootstrapSectionContent>((await ExportPayloadAsync(cutoff)).Content, BootstrapJson.Options)!;

    private static IEnumerable<Guid> IdsOf<T>(BootstrapSectionContent content) =>
        content.Entities[typeof(T).FullName!].Select(r => r.Values["Id"].GetGuid());

    private static IEnumerable<Guid> PaymentOrderIdsOf(BootstrapSectionContent content) =>
        content.Entities[typeof(Payment).FullName!].Select(r => r.Values["OrderId"].GetGuid());

    private static IEnumerable<Guid> TransferOrderIdsOf(BootstrapSectionContent content) =>
        content.Entities[typeof(OrderOwnershipTransfer).FullName!].Select(r => r.Values["OrderId"].GetGuid());
}
