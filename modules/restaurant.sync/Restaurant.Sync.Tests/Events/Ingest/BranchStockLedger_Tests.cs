using System;
using System.Linq;
using System.Threading.Tasks;
using Restaurant.Inventory;
using Restaurant.Inventory.Entities;
using Restaurant.Sync.Entities;
using Restaurant.Sync.Events;
using Shouldly;
using Volo.Abp.Data;
using Volo.Abp.Domain.Repositories;
using Volo.Abp.MultiTenancy;
using Xunit;

namespace Restaurant.Sync.Tests.Events.Ingest;

/// <summary>
/// Bulut, kutudan gelen stok hareketini yazarken miktarını şubenin stok kartına ve partisine uygular;
/// tüketimi ve parti seçimini yeniden hesaplamaz. Beklenen değerler kutunun aynı hareketlerle
/// vardığı değerlerdir: kart 10 kg ile başlar, satış partisiz tüketimde kartın numarasız partisinden düşer.
/// </summary>
public class BranchStockLedger_Tests : SyncEventIngestTestBase
{
    private const decimal UnitCost = 10m;

    /* AC-16, AC-17, AC-18 */

    [Fact]
    public async Task Should_Lower_Card_And_Create_Untracked_Batch_When_Sale_Arrives_From_Box()
    {
        var box = await ArrangeBoxAsync();
        var card = await ArrangeCardAsync(box, stock: 10m);
        var untracked = StockBatchId.Create(card.Id, null, null);

        await IngestAsync(box, Sale(box, card.Id, -4m, untracked));

        (await CardAsync(box, card.Id)).CurrentStock.ShouldBe(6m);
        var batch = (await BatchAsync(box, untracked)).ShouldNotBeNull();
        batch.Quantity.ShouldBe(-4m);
        batch.IsUntracked.ShouldBeTrue();
        batch.IngredientId.ShouldBe(card.Id);
    }

    /* AC-17 */

    [Fact]
    public async Task Should_Lower_Existing_Batch_When_Sale_Draws_From_It_On_Box()
    {
        var box = await ArrangeBoxAsync();
        var card = await ArrangeCardAsync(box, stock: 10m);
        var lot = await ArrangeBatchAsync(box, card, "LOT-353", quantity: 10m);

        await IngestAsync(box, Sale(box, card.Id, -4m, lot));

        (await CardAsync(box, card.Id)).CurrentStock.ShouldBe(6m);
        (await BatchAsync(box, lot))!.Quantity.ShouldBe(6m);
    }

    /* AC-19, AC-20 */

    [Fact]
    public async Task Should_Match_Box_Balance_And_Unit_Cost_When_Consumed_Line_Is_Wasted()
    {
        var box = await ArrangeBoxAsync();
        var card = await ArrangeCardAsync(box, stock: 10m);
        var untracked = StockBatchId.Create(card.Id, null, null);
        var lineKey = Guid.NewGuid();

        await IngestAsync(box, Sale(box, card.Id, -4m, untracked, lineKey));
        await IngestAsync(box, Sale(box, card.Id, 4m, untracked, lineKey));
        await IngestAsync(box, Sale(box, card.Id, -4m, untracked, lineKey, StockTransactionType.Waste));

        var stored = await CardAsync(box, card.Id);
        stored.CurrentStock.ShouldBe(6m);
        stored.UnitCost.ShouldBe(UnitCost);
        (await BatchAsync(box, untracked))!.Quantity.ShouldBe(-4m);
    }

    /* AC-21 */

    [Fact]
    public async Task Should_Accept_Sale_And_Go_Negative_When_Cloud_Balance_Is_Short()
    {
        var box = await ArrangeBoxAsync();
        var card = await ArrangeCardAsync(box, stock: 1m);

        var result = await IngestAsync(box, Sale(box, card.Id, -4m, StockBatchId.Create(card.Id, null, null)));

        result.Accepted.ShouldBeTrue();
        (await CardAsync(box, card.Id)).CurrentStock.ShouldBe(-3m);
    }

    /* AC-22 */

    [Fact]
    public async Task Should_Not_Change_Balance_Twice_When_Same_Event_Arrives_Again()
    {
        var box = await ArrangeBoxAsync();
        var card = await ArrangeCardAsync(box, stock: 10m);
        var input = await EventAsync(box, Sale(box, card.Id, -4m, StockBatchId.Create(card.Id, null, null)));

        (await Ingest.SubmitAsync(input)).Accepted.ShouldBeTrue();
        var again = await Ingest.SubmitAsync(input);

        again.IsDuplicate.ShouldBeTrue();
        (await CardAsync(box, card.Id)).CurrentStock.ShouldBe(6m);
    }

    /* Kutuda ilk hareketle açılan stok kartı bulutta da aynı kimlikle açılır. */

    [Fact]
    public async Task Should_Create_Card_With_Same_Id_When_Box_Opened_It_With_First_Sale()
    {
        var box = await ArrangeBoxAsync();
        var definition = await ArrangeDefinitionAsync(box);
        var cardId = IngredientStockCardId.Create(box.TenantId, definition.Id, box.BranchId);

        await IngestAsync(box, Sale(box, cardId, -2m, StockBatchId.Create(cardId, null, null)));

        var card = (await CardAsync(box, cardId)).ShouldNotBeNull();
        card.IngredientDefinitionId.ShouldBe(definition.Id);
        card.OrganizationUnitId.ShouldBe(box.BranchId);
        card.CurrentStock.ShouldBe(-2m);
    }

    /* Hareket bulutta güncellenirse bakiye değişmez: bakiye yalnız ilk yazımda uygulanır. */

    [Fact]
    public async Task Should_Not_Change_Balance_When_Later_Event_Of_Same_Transaction_Arrives()
    {
        var box = await ArrangeBoxAsync();
        var card = await ArrangeCardAsync(box, stock: 10m);
        var transaction = Sale(box, card.Id, -4m, StockBatchId.Create(card.Id, null, null));

        await IngestAsync(box, transaction, seq: 1);
        await IngestAsync(box, transaction, seq: 2);

        (await CardAsync(box, card.Id)).CurrentStock.ShouldBe(6m);
    }

    /* Spec 0011 AC-32 (bakiye), AC-16..AC-20: kutudaki gerçek satışın stok olayları bulut alımından geçer. */

    [Fact]
    public async Task Should_Match_Box_Card_And_Batches_When_Box_Sale_Stock_Events_Are_Ingested()
    {
        var box = await ArrangeBoxAsync();
        var shop = await BoxShop.ArrangeAsync(ServiceProvider, tenantId: box.TenantId, branchId: box.BranchId,
            userId: box.UserId, boxId: box.BoxId);
        var orders = shop.Get<Restaurant.Order.Services.IOrderAppService>();
        var order = await shop.OpenWithLineAsync(quantity: 2m);
        await shop.RunAsync(async () => order = await orders.AddLineAsync(order.Id,
            new Restaurant.Order.Dtos.AddOrderLineDto { ProductVariantId = shop.VariantId, Quantity = 1m }));
        var wasted = order.Lines.OrderBy(x => x.Id).Last().Id;
        await shop.RunAsync(async () => order = await orders.FireLinesAsync(order.Id,
            new Restaurant.Order.Dtos.OrderLineIdsDto { LineIds = order.Lines.Select(x => x.Id).ToList() }));
        await shop.RunAsync(async () => order = await orders.WasteLineAsync(order.Id, wasted,
            new Restaurant.Order.Dtos.WasteOrderLineDto { Reason = Restaurant.Order.WasteReason.CookingError }));

        var boxCard = await shop.ReadAsync(() => shop.Get<IRepository<Ingredient, Guid>>().GetAsync(shop.CardId));
        var boxBatches = await shop.ReadAsync(async () =>
            (await shop.Get<IRepository<StockBatch, Guid>>().GetListAsync(x => x.IngredientId == shop.CardId))
                .ToDictionary(x => x.Id, x => x.Quantity));
        var events = await shop.ReadAsync(async () =>
            (await shop.Get<IRepository<SyncEventOutbox, Guid>>().GetListAsync(x =>
                x.OrganizationUnitId == shop.BranchId && x.EventType == SyncEventTypes.StockTransaction))
                .OrderBy(x => x.BranchSeq).ToList());
        events.Count.ShouldBe(4);
        boxCard.CurrentStock.ShouldBe(4m); // 10 − 3 adet × 2 kg; iptal geri alınıp fire yazılır.

        await ForgetBoxStockAsync(shop, openingStock: 10m);
        foreach (var @event in events)
        {
            var result = await Ingest.SubmitAsync(HttpSyncEventClient.ToRequest(@event.ToEvent(box.BoxId), box.Credential));
            result.Error.ShouldBeNull();
        }

        var cloudCard = await CardAsync(box, shop.CardId);
        cloudCard.CurrentStock.ShouldBe(boxCard.CurrentStock);
        cloudCard.UnitCost.ShouldBe(boxCard.UnitCost);
        foreach (var (batchId, quantity) in boxBatches)
        {
            (await BatchAsync(box, batchId))!.Quantity.ShouldBe(quantity);
        }
    }

    /* Hareket yalnız gönderen şubenin kartını ve partisini değiştirebilir. */

    [Fact]
    public async Task Should_Reject_Permanently_And_Keep_Card_When_Sale_Targets_Other_Branch_Card()
    {
        var box = await ArrangeBoxAsync();
        var other = await ArrangeBoxAsync(box.TenantId);
        var foreign = await ArrangeCardAsync(other, stock: 10m);
        var transaction = Sale(box, foreign.Id, -4m, StockBatchId.Create(foreign.Id, null, null));

        var result = await Ingest.SubmitAsync(await EventAsync(box, transaction));

        result.IsPermanentFailure.ShouldBeTrue();
        result.Error.ShouldBe(SyncErrorCodes.EventScopeMismatch);
        (await CardAsync(other, foreign.Id)).CurrentStock.ShouldBe(10m);
        (await TransactionAsync(box, transaction.Id)).ShouldBeNull();
    }

    [Fact]
    public async Task Should_Reject_Permanently_And_Keep_Batch_When_Sale_Draws_From_Other_Branch_Batch()
    {
        var box = await ArrangeBoxAsync();
        var other = await ArrangeBoxAsync(box.TenantId);
        var card = await ArrangeCardAsync(box, stock: 10m);
        var foreignCard = await ArrangeCardAsync(other, stock: 10m);
        var foreignLot = await ArrangeBatchAsync(other, foreignCard, "LOT-B", quantity: 10m);
        var transaction = Sale(box, card.Id, -4m, foreignLot);

        var result = await Ingest.SubmitAsync(await EventAsync(box, transaction));

        result.IsPermanentFailure.ShouldBeTrue();
        result.Error.ShouldBe(SyncErrorCodes.EventScopeMismatch);
        (await BatchAsync(other, foreignLot))!.Quantity.ShouldBe(10m);
        (await CardAsync(box, card.Id)).CurrentStock.ShouldBe(10m);
        (await TransactionAsync(box, transaction.Id)).ShouldBeNull();
    }

    [Fact]
    public async Task Should_Reject_Other_Branch_Batch_When_Caller_Leaves_Filters_On()
    {
        var box = await ArrangeBoxAsync();
        var other = await ArrangeBoxAsync(box.TenantId);
        var card = await ArrangeCardAsync(box, stock: 10m);
        var foreignCard = await ArrangeCardAsync(other, stock: 10m);
        var foreignLot = await ArrangeBatchAsync(other, foreignCard, "LOT-B", quantity: 10m);
        var transaction = Sale(box, card.Id, -4m, foreignLot);

        using (GetRequiredService<ICurrentTenant>().Change(box.TenantId))
        {
            var currentOu = GetRequiredService<Restaurant.Shared.Data.ICurrentOrganizationUnit>();
            var previous = currentOu.Id;
            currentOu.Change(box.BranchId);
            using var branchFilter = GetRequiredService<IDataFilter>().Enable<Restaurant.Shared.Organizations.IMultiOrganizationUnit>();
            try
            {
                var exception = await Should.ThrowAsync<Volo.Abp.BusinessException>(() => WithUow(() =>
                    GetRequiredService<Restaurant.Inventory.Services.InventoryManager>().ApplyBranchStockTransactionAsync(transaction)));
                exception.Code.ShouldBe(InventoryErrorCodes.BranchStockTransactionScopeMismatch);
            }
            finally
            {
                currentOu.Change(previous);
            }
        }

        (await BatchAsync(other, foreignLot))!.Quantity.ShouldBe(10m);
    }

    /* ========================================
     * YARDIMCILAR
     * ======================================== */

    /// <summary>
    /// Bulut tarafını taklit eder: test host'unda kutu ile bulut aynı veritabanını kullanır. Kutunun stok
    /// hareketleri ve partileri silinir, kart açılış bakiyesine döner; olaylar bunları bulutta yeniden kurar.
    /// </summary>
    private static async Task ForgetBoxStockAsync(BoxShop shop, decimal openingStock)
    {
        await shop.ReadAsync(async () =>
        {
            await shop.Get<IRepository<StockTransaction, Guid>>().DeleteAsync(x => x.IngredientId == shop.CardId, autoSave: true);
            await shop.Get<IRepository<StockBatch, Guid>>().HardDeleteAsync(x => x.IngredientId == shop.CardId, autoSave: true);
            var card = await shop.Get<IRepository<Ingredient, Guid>>().GetAsync(shop.CardId);
            card.AdjustStock(openingStock - card.CurrentStock, "Bulut başlangıcı", allowNegative: true);
            await shop.Get<IRepository<Ingredient, Guid>>().UpdateAsync(card, autoSave: true);
            return true;
        });
    }

    private StockTransaction Sale(Box box, Guid cardId, decimal quantity, Guid batchId, Guid? lineKey = null,
        StockTransactionType type = StockTransactionType.Sale)
    {
        using (GetRequiredService<ICurrentTenant>().Change(box.TenantId))
        {
            return new StockTransaction(Guid.NewGuid(), cardId, quantity, type, UnitCost, box.BranchId,
                referenceNumber: "SIP-353", orderLineId: 3, notes: "kutu satışı", batchId: batchId,
                orderLineKey: lineKey ?? Guid.NewGuid());
        }
    }

    private async Task<Restaurant.Sync.Dtos.SubmitSyncEventDto> EventAsync(Box box, StockTransaction transaction, long seq = 1) =>
        Event(box, SyncEventTypes.StockTransaction, transaction.Id, seq, await BodyAsync(transaction, box.TenantId));

    private async Task<Restaurant.Sync.Dtos.SubmitSyncEventResultDto> IngestAsync(Box box, StockTransaction transaction, long seq = 1)
    {
        var result = await Ingest.SubmitAsync(await EventAsync(box, transaction, seq));
        result.Error.ShouldBeNull();
        return result;
    }

    private async Task<IngredientDefinition> ArrangeDefinitionAsync(Box box)
    {
        var code = Guid.NewGuid().ToString("N")[..8];
        IngredientDefinition definition = null!;
        using (GetRequiredService<ICurrentTenant>().Change(box.TenantId))
        {
            await WithUow(async () =>
            {
                definition = new IngredientDefinition(Guid.NewGuid(), $"Bakiye {code}", $"BAK-{code}",
                    new UnitOfMeasure("kg", "Kilogram", UnitType.Weight));
                await GetRequiredService<IRepository<IngredientDefinition, Guid>>().InsertAsync(definition, autoSave: true);
            });
        }

        return definition;
    }

    private async Task<Ingredient> ArrangeCardAsync(Box box, decimal stock)
    {
        var definition = await ArrangeDefinitionAsync(box);
        Ingredient card = null!;
        using (GetRequiredService<ICurrentTenant>().Change(box.TenantId))
        {
            await WithUow(async () =>
            {
                card = new Ingredient(IngredientStockCardId.Create(box.TenantId, definition.Id, box.BranchId), definition.Id, UnitCost)
                    { OrganizationUnitId = box.BranchId };
                card.AdjustStock(stock, "Açılış stoğu");
                await GetRequiredService<IRepository<Ingredient, Guid>>().InsertAsync(card, autoSave: true);
            });
        }

        return card;
    }

    /// <summary>Bulutta mal kabulle oluşmuş parti; kimliği kutudaki ile aynı kuraldan gelir.</summary>
    private async Task<Guid> ArrangeBatchAsync(Box box, Ingredient card, string number, decimal quantity)
    {
        using (GetRequiredService<ICurrentTenant>().Change(box.TenantId))
        {
            var currentOu = GetRequiredService<Restaurant.Shared.Data.ICurrentOrganizationUnit>();
            var previous = currentOu.Id;
            currentOu.Change(box.BranchId);
            try
            {
                Guid batchId = default;
                await WithUow(async () =>
                {
                    var manager = GetRequiredService<Restaurant.Inventory.Services.InventoryManager>();
                    var received = await manager.AddStockAsync(card.Id, quantity, "kg", StockTransactionType.Purchase,
                        unitCost: UnitCost, batchNumber: number, expirationDate: DateTime.Today.AddDays(30), overrideBranchFreeze: true);
                    batchId = received.BatchId!.Value;
                    // Mal kabul kartı da artırır; testin başlangıç bakiyesi kartın kendi değeridir.
                    var stored = await GetRequiredService<IRepository<Ingredient, Guid>>().GetAsync(card.Id);
                    stored.AdjustStock(-quantity, "Test başlangıcı", allowNegative: true);
                });
                return batchId;
            }
            finally
            {
                currentOu.Change(previous);
            }
        }
    }

    private async Task<Ingredient> CardAsync(Box box, Guid id)
    {
        Ingredient card = null!;
        using (GetRequiredService<ICurrentTenant>().Change(box.TenantId))
        {
            await WithUnfilteredUow(async () => card = await GetRequiredService<IRepository<Ingredient, Guid>>().GetAsync(id));
        }

        return card;
    }

    private async Task<StockTransaction?> TransactionAsync(Box box, Guid id)
    {
        StockTransaction? transaction = null;
        using (GetRequiredService<ICurrentTenant>().Change(box.TenantId))
        {
            await WithUnfilteredUow(async () =>
                transaction = await GetRequiredService<IRepository<StockTransaction, Guid>>().FindAsync(id));
        }

        return transaction;
    }

    private async Task<StockBatch?> BatchAsync(Box box, Guid id)
    {
        StockBatch? batch = null;
        using (GetRequiredService<ICurrentTenant>().Change(box.TenantId))
        {
            await WithUnfilteredUow(async () => batch = await GetRequiredService<IRepository<StockBatch, Guid>>().FindAsync(id));
        }

        return batch;
    }
}
