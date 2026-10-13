using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Text.Json;
using System.Threading.Tasks;
using Restaurant.Inventory;
using Restaurant.Inventory.Dtos.StockCountDtos;
using Restaurant.Inventory.Dtos.StockTransactionDtos;
using Restaurant.Inventory.Dtos.StockTransferDtos;
using Restaurant.Inventory.Entities;
using Restaurant.Inventory.Services;
using Restaurant.Shared.Organizations;
using Restaurant.Shared.Sync;
using Restaurant.Sync.Bootstrap;
using Restaurant.Sync.Entities;
using Restaurant.Sync.Events;
using Restaurant.Sync.Tests.Outbox;
using Shouldly;
using Volo.Abp.Domain.Repositories;
using Volo.Abp.Identity;
using Volo.Abp.Timing;
using Xunit;

namespace Restaurant.Sync.Tests.Events.Capture;

/// <summary>
/// Kutudaki envanter işlemleri komut yazmaz; değiştirdikleri belge, satınalma siparişi ve stok
/// hareketleri olay olarak yazılır. İşlemler gerçek uygulama servisleriyle ve kutunun istek
/// bağlamıyla çalışır.
/// </summary>
public class InventoryCapture_Tests : SyncIntegrationTestBase
{
    private static readonly Type[] InventoryServices =
    {
        typeof(GoodsReceiptAppService), typeof(ProductionOrderAppService), typeof(PurchaseOrderAppService),
        typeof(StockCountAppService), typeof(StockTransactionAppService), typeof(StockTransferAppService),
        typeof(SupplierReturnAppService)
    };

    [Fact]
    public void Should_Carry_No_Command_Mark_And_Fifteen_Branch_Operation_Marks_On_Inventory_Operations()
    {
        var methods = InventoryServices.SelectMany(x => x.GetMethods()).ToList();

        methods.Where(x => x.GetCustomAttribute<SyncCommandAttribute>(inherit: true) != null).Select(x => x.Name).ShouldBeEmpty();
        methods.Count(x => x.GetCustomAttribute<BranchOperationAttribute>(inherit: true) != null).ShouldBe(15);
    }

    [Fact]
    public async Task Should_Write_Event_And_No_Command_When_Stock_Count_Is_Created_On_Box()
    {
        var shop = await ArrangeShopAsync();

        await shop.RunAsync(() => Counts(shop).CreateAsync(new CreateStockCountDto { IsFullCount = true }));

        (await CommandsAsync(shop)).ShouldBeEmpty();
        (await EventsOfAsync(shop)).Select(x => x.EventType).ShouldBe(new[] { SyncEventTypes.StockCount });
    }

    [Fact]
    public async Task Should_Write_Approved_State_And_Adjustment_When_Stock_Count_Is_Approved_On_Box()
    {
        var shop = await ArrangeShopAsync();
        StockCountDto count = null!;

        await shop.RunAsync(async () => count = await Counts(shop).CreateAsync(new CreateStockCountDto
        {
            IsFullCount = false,
            IngredientIds = new List<Guid> { shop.CardId }
        }));
        await shop.RunAsync(() => Counts(shop).StartAsync(count.Id));
        await shop.RunAsync(() => Counts(shop).SetLineActualQuantityAsync(count.Id, shop.CardId,
            new SetStockCountLineActualQuantityDto { Quantity = 8m, UnitCode = "kg" }));
        await shop.RunAsync(() => Counts(shop).ApproveAsync(count.Id));

        (await CommandsAsync(shop)).ShouldBeEmpty();
        var last = Body((await EventsOfAsync(shop, SyncEventTypes.StockCount)).Last());
        last.Values["Status"].GetInt32().ShouldBe((int)StockCountStatus.Approved);
        var adjustment = (await StockEventsAsync(shop)).ShouldHaveSingleItem();
        adjustment.Values["Type"].GetInt32().ShouldBe((int)StockTransactionType.Adjustment);
        adjustment.Values["Quantity"].GetDecimal().ShouldBe(-2m);
    }

    [Fact]
    public async Task Should_Write_Sent_State_And_Source_Movements_When_Transfer_Is_Sent_On_Box()
    {
        var shop = await ArrangeShopAsync();
        var destination = await ArrangeBranchAsync(shop);
        StockTransferDto transfer = null!;

        await shop.RunAsync(async () => transfer = await Transfers(shop).CreateAsync(new CreateStockTransferDto
        {
            DestinationOrganizationUnitId = destination,
            Lines = { new CreateStockTransferLineDto { IngredientDefinitionId = shop.DefinitionId, SentQuantity = 2m, UnitCode = "kg" } }
        }));
        await shop.RunAsync(() => Transfers(shop).SendAsync(transfer.Id));

        (await CommandsAsync(shop)).ShouldBeEmpty();
        Body((await EventsOfAsync(shop, SyncEventTypes.StockTransfer)).Last())
            .Values["Status"].GetInt32().ShouldBe((int)StockTransferStatus.Sent);
        var movement = (await StockEventsAsync(shop)).ShouldHaveSingleItem();
        movement.Values["Type"].GetInt32().ShouldBe((int)StockTransactionType.Transfer);
        movement.Values["Quantity"].GetDecimal().ShouldBe(-2m);
        movement.Values["OrganizationUnitId"].GetGuid().ShouldBe(shop.BranchId);
    }

    [Fact]
    public async Task Should_Not_Write_Source_Stock_When_Destination_Box_Cancels_Sent_Transfer()
    {
        var shop = await ArrangeShopAsync();
        var source = await ArrangeBranchAsync(shop);
        var transfer = new StockTransfer(Guid.NewGuid(), source, shop.BranchId, $"TR-{Guid.NewGuid():N}"[..12]);
        transfer.AddLines(new[] { (shop.DefinitionId, 2m, "kg") });
        transfer.Send(shop.UserId, DateTime.Now, new Dictionary<Guid, decimal> { [shop.DefinitionId] = 5m });
        // Transfer kutuya başlangıç paketiyle inmiştir; kutunun kendi işlemi değildir.
        await shop.UowAsync(async () =>
        {
            using var import = BootstrapImportScope.Begin();
            await shop.Get<IRepository<StockTransfer, Guid>>().InsertAsync(transfer, autoSave: true);
        });

        await shop.RunAsync(() => Transfers(shop).CancelAsync(transfer.Id));

        var sourceMovements = await shop.ReadAsync(() =>
            shop.Get<IRepository<StockTransaction, Guid>>().GetListAsync(x => x.OrganizationUnitId == source));
        sourceMovements.ShouldBeEmpty();
        Body((await EventsOfAsync(shop, SyncEventTypes.StockTransfer)).ShouldHaveSingleItem())
            .Values["Status"].GetInt32().ShouldBe((int)StockTransferStatus.Cancelled);
        (await StockEventsAsync(shop)).ShouldBeEmpty();
    }

    /// <summary>
    /// Üretim emri servisinin kutuda yaptığı yazımlar: bileşen çıkışı, çıktı girişi ve üretim emri.
    /// Servis test host'unda çalıştırılamıyor: test SQLite şemasında reçete kaleminin malzeme tanımı bağı
    /// tanım varken de reddediliyor. Servisin komut işareti taşımadığını yukarıdaki yansıma testi gösterir.
    /// </summary>
    [Fact]
    public async Task Should_Write_Production_Event_And_Movements_When_Production_Is_Recorded_On_Box()
    {
        var shop = await ArrangeShopAsync();
        var output = await ArrangeOutputDefinitionAsync(shop);
        var productionId = Guid.NewGuid();

        await shop.RunAsync(async () =>
        {
            var inventory = shop.Get<InventoryManager>();
            var outputCard = await inventory.GetOrCreateIngredientAsync(output, shop.BranchId);
            await inventory.ConsumeStockAsync(shop.CardId, 2m, "kg", StockTransactionType.Production, referenceNumber: "PR-1");
            await inventory.AddStockAsync(outputCard.Id, 2m, "kg", StockTransactionType.Production, unitCost: 5m, referenceNumber: "PR-1");
            var production = new ProductionOrder(productionId, shop.BranchId, Guid.NewGuid(), output, "PR-1", DateTime.Now,
                2m, 2m, "kg", "TRY");
            production.AddLine(shop.DefinitionId, "kg", 2m, 0m, 2m, 5m, 10m);
            await shop.Get<IRepository<ProductionOrder, Guid>>().InsertAsync(production, autoSave: true);
        });

        (await CommandsAsync(shop)).ShouldBeEmpty();
        (await EventsOfAsync(shop, SyncEventTypes.ProductionOrder)).Count.ShouldBe(1);
        var movements = await StockEventsAsync(shop);
        movements.Count(x => x.Values["Quantity"].GetDecimal() < 0).ShouldBe(1);
        movements.Count(x => x.Values["Quantity"].GetDecimal() > 0).ShouldBe(1);
        movements.ShouldAllBe(x => x.Values["Type"].GetInt32() == (int)StockTransactionType.Production);
    }

    [Fact]
    public async Task Should_Write_Movement_And_No_Command_When_Manual_Waste_Is_Recorded_On_Box()
    {
        var shop = await ArrangeShopAsync();

        await shop.RunAsync(() => shop.Get<IStockTransactionAppService>().CreateAsync(new CreateStockTransactionDto
        {
            IngredientDefinitionId = shop.DefinitionId,
            Quantity = 1m,
            UnitCode = "kg",
            Type = (int)StockTransactionType.Waste,
            Notes = "Kırık şişe"
        }));

        (await CommandsAsync(shop)).ShouldBeEmpty();
        var waste = (await StockEventsAsync(shop)).ShouldHaveSingleItem();
        waste.Values["Type"].GetInt32().ShouldBe((int)StockTransactionType.Waste);
        var card = await shop.ReadAsync(() => shop.Get<IRepository<Ingredient, Guid>>().GetAsync(shop.CardId));
        waste.Values["IngredientUnitCostAfter"].GetDecimal().ShouldBe(card.UnitCost);
    }

    [Fact]
    public async Task Should_Take_Stock_Count_Start_Time_From_Box_Clock_When_It_Differs_From_Abp_Clock()
    {
        var shop = await ArrangeShopAsync();
        var boxClock = GetRequiredService<ShiftableBranchBoxClock>();
        var abpNow = GetRequiredService<IClock>().Now;
        StockCountDto count = null!;

        await shop.RunAsync(async () => count = await Counts(shop).CreateAsync(new CreateStockCountDto { IsFullCount = true }));
        boxClock.Shift(TimeSpan.FromHours(3));
        try
        {
            await shop.RunAsync(() => Counts(shop).StartAsync(count.Id));
        }
        finally
        {
            boxClock.Shift(TimeSpan.Zero);
        }

        var stored = await shop.ReadAsync(() => shop.Get<IRepository<StockCount, Guid>>().GetAsync(count.Id));
        (stored.SnapshotTime!.Value - abpNow).ShouldBeGreaterThan(TimeSpan.FromHours(2.9));
    }

    /* ========================================
     * YARDIMCILAR
     * ======================================== */

    private Task<BoxShop> ArrangeShopAsync() => BoxShop.ArrangeAsync(ServiceProvider);

    private static IStockCountAppService Counts(BoxShop shop) => shop.Get<IStockCountAppService>();

    private static IStockTransferAppService Transfers(BoxShop shop) => shop.Get<IStockTransferAppService>();

    /// <summary>Kutunun şubesi dışında bir şube (transferin karşı tarafı).</summary>
    private static async Task<Guid> ArrangeBranchAsync(BoxShop shop)
    {
        var branchId = Guid.NewGuid();
        await shop.UowAsync(() => shop.Get<OrganizationUnitManager>().CreateAsync(
            new OrganizationUnit(branchId, $"Karşı şube {branchId:N}", tenantId: shop.TenantId)));
        return branchId;
    }

    /// <summary>Üretimin çıktısı olan ara ürünün tanımı.</summary>
    private static async Task<Guid> ArrangeOutputDefinitionAsync(BoxShop shop)
    {
        var code = Guid.NewGuid().ToString("N")[..8];
        var output = new IngredientDefinition(Guid.NewGuid(), $"Sos {code}", $"SOS-{code}",
            new UnitOfMeasure("kg", "Kilogram", UnitType.Weight));
        await shop.UowAsync(() => shop.Get<IRepository<IngredientDefinition, Guid>>().InsertAsync(output, autoSave: true));
        return output.Id;
    }

    private static BootstrapRow Body(SyncEventOutbox @event) =>
        JsonSerializer.Deserialize<BootstrapRow>(@event.BodyJson, BootstrapJson.Options)!;

    private static Task<List<SyncCommand>> CommandsAsync(BoxShop shop) => shop.ReadAsync(() =>
        shop.Get<IRepository<SyncCommand, Guid>>().GetListAsync(x => x.OrganizationUnitId == shop.BranchId));

    private static Task<List<SyncEventOutbox>> EventsOfAsync(BoxShop shop, string? eventType = null) => shop.ReadAsync(async () =>
        (await shop.Get<IRepository<SyncEventOutbox, Guid>>().GetQueryableAsync())
            .Where(x => x.OrganizationUnitId == shop.BranchId && (eventType == null || x.EventType == eventType))
            .OrderBy(x => x.BranchSeq).ToList());

    private static async Task<List<BootstrapRow>> StockEventsAsync(BoxShop shop) =>
        (await EventsOfAsync(shop, SyncEventTypes.StockTransaction)).Select(Body).ToList();
}
