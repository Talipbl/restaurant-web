using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;
using Restaurant.Inventory;
using Restaurant.Inventory.Entities;
using Restaurant.Shared.Entities;
using Restaurant.Shared.Organizations;
using Restaurant.Sync.Bootstrap;
using Restaurant.Sync.Events;
using Shouldly;
using Volo.Abp.Domain.Repositories;
using Volo.Abp.Identity;
using Volo.Abp.MultiTenancy;
using Xunit;

namespace Restaurant.Sync.Tests.Events.Ingest;

/// <summary>
/// Kutudan gelen envanter belgeleri ve satınalma siparişi bulutta yeniden çalıştırılmadan yazılır.
/// Belgenin satırı satır anahtarıyla eşlenir; satınalma siparişini kutu oluşturmaz ve yalnız gönderilmiş
/// siparişe yazar; transferde her şube yalnız kendi tarafının durumunu yazar.
/// </summary>
public class InventoryProjection_Tests : SyncEventIngestTestBase
{
    /* Satır anahtarı */

    [Fact]
    public async Task Should_Apply_Stock_Count_Without_Line_Key_Hold_When_Lines_Carry_Keys()
    {
        var box = await ArrangeBoxAsync();
        var card = await ArrangeCardAsync(box, stock: 10m);
        var count = Count(box, (card.Id, 10m));

        var result = await Ingest.SubmitAsync(Event(box, SyncEventTypes.StockCount, count.Id, 1, await BodyAsync(count, box.TenantId)));

        result.Error.ShouldBeNull();
        (await FlagsAsync(box.TenantId, count.Id)).ShouldBeEmpty();
        (await CloudAsync<StockCount>(box.TenantId, count.Id))!.Lines.Count.ShouldBe(1);
    }

    [Fact]
    public async Task Should_Update_Same_Line_When_Later_Stock_Count_Event_Arrives()
    {
        var box = await ArrangeBoxAsync();
        var card = await ArrangeCardAsync(box, stock: 10m);
        var count = Count(box, (card.Id, 10m));
        await IngestAsync(box, SyncEventTypes.StockCount, count, 1);

        count.SetLineActualQuantity(card.Id, 8m, 10m, DateTime.Now);
        await IngestAsync(box, SyncEventTypes.StockCount, count, 2);

        var stored = (await CloudAsync<StockCount>(box.TenantId, count.Id))!;
        stored.Lines.Count.ShouldBe(1);
        stored.Lines.Single().LineKey.ShouldBe(count.Lines.Single().LineKey);
        stored.Lines.Single().ActualQuantity.ShouldBe(8m);
    }

    [Fact]
    public async Task Should_Keep_Lines_Separate_When_Two_Branches_Send_Same_Local_Line_Id()
    {
        var first = await ArrangeBoxAsync();
        var second = await ArrangeBoxAsync(first.TenantId);
        var firstCard = await ArrangeCardAsync(first, stock: 10m);
        var secondCard = await ArrangeCardAsync(second, stock: 10m);
        var firstCount = Count(first, (firstCard.Id, 10m));
        var secondCount = Count(second, (secondCard.Id, 4m));

        await IngestAsync(first, SyncEventTypes.StockCount, firstCount, 1, body => SetLineId(body, 7));
        await IngestAsync(second, SyncEventTypes.StockCount, secondCount, 1, body => SetLineId(body, 7));

        (await CloudAsync<StockCount>(first.TenantId, firstCount.Id))!.Lines.Single().IngredientId.ShouldBe(firstCard.Id);
        var secondStored = (await CloudAsync<StockCount>(first.TenantId, secondCount.Id))!;
        secondStored.Lines.Single().IngredientId.ShouldBe(secondCard.Id);
        secondStored.Lines.Single().TheoreticalQuantity.ShouldBe(4m);
    }

    [Fact]
    public async Task Should_Point_Supplier_Return_Line_To_Cloud_Receipt_Line_When_Applied()
    {
        var box = await ArrangeBoxAsync();
        var (supplier, definition, receipt) = await ArrangeReceiptAsync(box);
        var receiptLine = receipt.Lines.Single();
        var supplierReturn = Return(box, supplier, receipt, receiptLine.LineKey, definition.Id, localReceiptLineId: receiptLine.Id + 1000);

        await IngestAsync(box, SyncEventTypes.SupplierReturn, supplierReturn, 1);

        var stored = (await CloudAsync<SupplierReturn>(box.TenantId, supplierReturn.Id))!;
        stored.Lines.Single().GoodsReceiptLineId.ShouldBe(receiptLine.Id);
        stored.Lines.Single().GoodsReceiptLineKey.ShouldBe(receiptLine.LineKey);
    }

    [Fact]
    public async Task Should_Wait_When_Supplier_Return_Receipt_Line_Is_Not_In_Cloud()
    {
        var box = await ArrangeBoxAsync();
        var (supplier, definition, receipt) = await ArrangeReceiptAsync(box);
        var supplierReturn = Return(box, supplier, receipt, Guid.NewGuid(), definition.Id, localReceiptLineId: 1);

        var result = await Ingest.SubmitAsync(Event(box, SyncEventTypes.SupplierReturn, supplierReturn.Id, 1,
            await BodyAsync(supplierReturn, box.TenantId)));

        result.IsPermanentFailure.ShouldBeFalse();
        result.Error.ShouldBe(SyncErrorCodes.EventDependencyMissing);
        (await CloudAsync<SupplierReturn>(box.TenantId, supplierReturn.Id)).ShouldBeNull();
    }

    /* Belgeler yeniden çalıştırılmaz */

    [Fact]
    public async Task Should_Keep_Box_Theoretical_Quantity_And_Difference_When_Stock_Count_Is_Applied()
    {
        var box = await ArrangeBoxAsync();
        var card = await ArrangeCardAsync(box, stock: 10m);
        var count = Count(box, (card.Id, 7m));
        count.SetLineActualQuantity(card.Id, 5m, 7m, DateTime.Now);

        await IngestAsync(box, SyncEventTypes.StockCount, count, 1);

        var line = (await CloudAsync<StockCount>(box.TenantId, count.Id))!.Lines.Single();
        line.TheoreticalQuantity.ShouldBe(7m);
        line.DifferenceQuantity.ShouldBe(-2m);
    }

    [Fact]
    public async Task Should_Not_Freeze_Branch_In_Cloud_When_Full_Count_Is_Started_Or_Approved()
    {
        var box = await ArrangeBoxAsync();
        var card = await ArrangeCardAsync(box, stock: 10m);
        StockCount count;
        using (GetRequiredService<ICurrentTenant>().Change(box.TenantId))
        {
            count = new StockCount(Guid.NewGuid(), box.BranchId, $"SC-{Guid.NewGuid():N}"[..12], isFullCount: true);
        }

        count.Start(new[] { (card.Id, 10m, 2m) }, DateTime.Now);
        await IngestAsync(box, SyncEventTypes.StockCount, count, 1);
        (await IsStockFrozenAsync(box)).ShouldBeFalse();

        count.SetLineActualQuantity(card.Id, 9m, 10m, DateTime.Now);
        count.Approve(box.UserId, DateTime.Now);
        await IngestAsync(box, SyncEventTypes.StockCount, count, 2);

        (await IsStockFrozenAsync(box)).ShouldBeFalse();
        (await CloudAsync<StockCount>(box.TenantId, count.Id))!.Status.ShouldBe(StockCountStatus.Approved);
    }

    private async Task<bool> IsStockFrozenAsync(Box box)
    {
        BranchOperationState? state = null;
        using (GetRequiredService<ICurrentTenant>().Change(box.TenantId))
        {
            await WithUnfilteredUow(async () => state = await GetRequiredService<BranchOperationStateManager>().FindAsync(box.BranchId));
        }

        return state?.IsStockFrozen ?? false;
    }

    [Fact]
    public async Task Should_Keep_Box_Component_Cost_When_Production_Order_Is_Applied()
    {
        var box = await ArrangeBoxAsync();
        var definition = await ArrangeDefinitionAsync(box);
        ProductionOrder production;
        using (GetRequiredService<ICurrentTenant>().Change(box.TenantId))
        {
            production = new ProductionOrder(Guid.NewGuid(), box.BranchId, Guid.NewGuid(), definition.Id,
                $"PR-{Guid.NewGuid():N}"[..12], DateTime.Now, 4m, 4m, "kg", "TRY");
        }

        production.AddLine(definition.Id, "kg", 2m, 0m, 2m, unitCost: 3.33m, totalCost: 6.66m);

        await IngestAsync(box, SyncEventTypes.ProductionOrder, production, 1);

        var stored = (await CloudAsync<ProductionOrder>(box.TenantId, production.Id))!;
        stored.Lines.Single().UnitCost.ShouldBe(3.33m);
        stored.Lines.Single().TotalCost.ShouldBe(6.66m);
        stored.TotalComponentCost.ShouldBe(production.TotalComponentCost);
    }

    /* Satınalma siparişi */

    [Fact]
    public async Task Should_Reject_Permanently_When_Purchase_Order_Is_Unknown_To_Cloud()
    {
        var box = await ArrangeBoxAsync();
        PurchaseOrder order;
        using (GetRequiredService<ICurrentTenant>().Change(box.TenantId))
        {
            order = new PurchaseOrder(Guid.NewGuid(), box.BranchId, Guid.NewGuid(), "SA-KUTU", DateTime.Now, "TRY");
        }

        var result = await Ingest.SubmitAsync(Event(box, SyncEventTypes.PurchaseOrder, order.Id, 1, await BodyAsync(order, box.TenantId)));

        result.IsPermanentFailure.ShouldBeTrue();
        result.Error.ShouldBe(SyncErrorCodes.EventAggregateNotCreatable);
        (await CloudAsync<PurchaseOrder>(box.TenantId, order.Id)).ShouldBeNull();
    }

    [Fact]
    public async Task Should_Reject_Permanently_When_Purchase_Order_Was_Not_Sent()
    {
        var box = await ArrangeBoxAsync();
        var supplier = await ArrangeSupplierAsync(box);
        var order = await ArrangePurchaseOrderAsync(box, supplier, send: false);
        order.SetNotes("kutudan");

        var result = await Ingest.SubmitAsync(Event(box, SyncEventTypes.PurchaseOrder, order.Id, 1, await BodyAsync(order, box.TenantId)));

        result.IsPermanentFailure.ShouldBeTrue();
        result.Error.ShouldBe(SyncErrorCodes.EventAuthorityMismatch);
        (await CloudAsync<PurchaseOrder>(box.TenantId, order.Id))!.Notes.ShouldBeNull();
    }

    [Fact]
    public async Task Should_Close_Order_In_Cloud_When_Sent_Order_Is_Closed_On_Box()
    {
        var box = await ArrangeBoxAsync();
        var supplier = await ArrangeSupplierAsync(box);
        var order = await ArrangePurchaseOrderAsync(box, supplier, send: true, await ArrangeDefinitionAsync(box));
        order.Close();

        await IngestAsync(box, SyncEventTypes.PurchaseOrder, order, 1);

        (await CloudAsync<PurchaseOrder>(box.TenantId, order.Id))!.Status.ShouldBe(PurchaseOrderStatus.Closed);
    }

    [Fact]
    public async Task Should_Reject_With_Scope_Mismatch_When_Event_Targets_Another_Branchs_Unsent_Order()
    {
        var owner = await ArrangeBoxAsync();
        var other = await ArrangeBoxAsync(owner.TenantId);
        var supplier = await ArrangeSupplierAsync(owner);
        var order = await ArrangePurchaseOrderAsync(owner, supplier, send: false);

        var result = await Ingest.SubmitAsync(Event(other, SyncEventTypes.PurchaseOrder, order.Id, 1,
            await BodyAsync(order, owner.TenantId, new Dictionary<string, object?> { ["OrganizationUnitId"] = other.BranchId })));

        result.IsPermanentFailure.ShouldBeTrue();
        result.Error.ShouldBe(SyncErrorCodes.EventScopeMismatch);
        (await CloudAsync<PurchaseOrder>(owner.TenantId, order.Id))!.OrganizationUnitId.ShouldBe(owner.BranchId);
    }

    /* Transfer */

    [Fact]
    public async Task Should_Reject_Permanently_When_Transfer_Is_Between_Two_Other_Branches()
    {
        var box = await ArrangeBoxAsync();
        var transfer = Transfer(box, Guid.NewGuid(), Guid.NewGuid());

        var result = await Ingest.SubmitAsync(Event(box, SyncEventTypes.StockTransfer, transfer.Id, 1, await BodyAsync(transfer, box.TenantId)));

        result.IsPermanentFailure.ShouldBeTrue();
        result.Error.ShouldBe(SyncErrorCodes.EventScopeMismatch);
        (await CloudAsync<StockTransfer>(box.TenantId, transfer.Id)).ShouldBeNull();
    }

    [Fact]
    public async Task Should_Reject_Permanently_When_Destination_Box_Sends_Sent_Transfer()
    {
        var box = await ArrangeBoxAsync();
        var transfer = Transfer(box, Guid.NewGuid(), box.BranchId);
        transfer.Send(box.UserId, DateTime.Now, new Dictionary<Guid, decimal>());

        var result = await Ingest.SubmitAsync(Event(box, SyncEventTypes.StockTransfer, transfer.Id, 1, await BodyAsync(transfer, box.TenantId)));

        result.IsPermanentFailure.ShouldBeTrue();
        result.Error.ShouldBe(SyncErrorCodes.EventTransferSideMismatch);
    }

    [Fact]
    public async Task Should_Reject_Permanently_When_Source_Box_Sends_Received_Transfer()
    {
        var box = await ArrangeBoxAsync();
        var transfer = Transfer(box, box.BranchId, Guid.NewGuid());
        transfer.Send(box.UserId, DateTime.Now, new Dictionary<Guid, decimal>());
        await IngestAsync(box, SyncEventTypes.StockTransfer, transfer, 1);
        transfer.Receive(box.UserId, DateTime.Now, new Dictionary<int, decimal>());

        var result = await Ingest.SubmitAsync(Event(box, SyncEventTypes.StockTransfer, transfer.Id, 2, await BodyAsync(transfer, box.TenantId)));

        result.IsPermanentFailure.ShouldBeTrue();
        result.Error.ShouldBe(SyncErrorCodes.EventTransferSideMismatch);
    }

    [Theory]
    [InlineData(StockTransferStatus.Received)]
    [InlineData(StockTransferStatus.Cancelled)]
    public async Task Should_Reject_Permanently_When_Destination_Box_Sends_A_Transfer_Unknown_To_The_Cloud(StockTransferStatus status)
    {
        var destination = await ArrangeBoxAsync();
        var source = await ArrangeBoxAsync(destination.TenantId);
        var transfer = Transfer(destination, source.BranchId, destination.BranchId);
        transfer.Send(source.UserId, DateTime.Now, new Dictionary<Guid, decimal>());
        if (status == StockTransferStatus.Received)
        {
            transfer.Receive(destination.UserId, DateTime.Now, new Dictionary<int, decimal>());
        }
        else
        {
            transfer.Cancel(DateTime.Now);
        }

        var result = await Ingest.SubmitAsync(Event(destination, SyncEventTypes.StockTransfer, transfer.Id, 1,
            await BodyAsync(transfer, destination.TenantId)));

        result.IsPermanentFailure.ShouldBeTrue();
        result.Error.ShouldBe(SyncErrorCodes.EventAggregateNotCreatable);
        (await CloudAsync<StockTransfer>(destination.TenantId, transfer.Id)).ShouldBeNull();
    }

    [Fact]
    public async Task Should_Not_Flag_And_Keep_Cancelled_When_Source_Sends_A_Transfer_Cancelled_In_The_Cloud()
    {
        var destination = await ArrangeBoxAsync();
        var source = await ArrangeBoxAsync(destination.TenantId);
        var transfer = Transfer(destination, source.BranchId, destination.BranchId);
        await IngestAsync(source, SyncEventTypes.StockTransfer, transfer, 1);
        var draft = (await CloudAsync<StockTransfer>(destination.TenantId, transfer.Id))!;
        draft.Cancel(DateTime.Now);
        await IngestAsync(destination, SyncEventTypes.StockTransfer, draft, 1);

        transfer.Send(source.UserId, DateTime.Now, new Dictionary<Guid, decimal>());
        await IngestAsync(source, SyncEventTypes.StockTransfer, transfer, 2);

        // Gönderimin düştüğü stoğu iptal kaynağın kutusuna inince kutu geri yükler; bulut mutabakat işareti açmaz.
        (await CloudAsync<StockTransfer>(destination.TenantId, transfer.Id))!.Status.ShouldBe(StockTransferStatus.Cancelled);
        (await FlagsAsync(destination.TenantId, transfer.Id)).ShouldBeEmpty();
        (await FlagsAsync(source.TenantId, transfer.Id)).ShouldBeEmpty();
    }

    [Fact]
    public async Task Should_Keep_Receipt_When_Late_Sent_State_Arrives_From_Source()
    {
        var destination = await ArrangeBoxAsync();
        var source = await ArrangeBoxAsync(destination.TenantId);
        var transfer = Transfer(destination, source.BranchId, destination.BranchId);
        await IngestAsync(source, SyncEventTypes.StockTransfer, transfer, 1);
        transfer.Send(source.UserId, DateTime.Now, new Dictionary<Guid, decimal>());
        var sentBody = await BodyAsync(transfer, destination.TenantId);
        transfer.Receive(destination.UserId, DateTime.Now, new Dictionary<int, decimal>());
        await IngestAsync(destination, SyncEventTypes.StockTransfer, transfer, 1);

        var late = await Ingest.SubmitAsync(Event(source, SyncEventTypes.StockTransfer, transfer.Id, 2, sentBody));

        late.Accepted.ShouldBeTrue();
        (await CloudAsync<StockTransfer>(destination.TenantId, transfer.Id))!.Status.ShouldBe(StockTransferStatus.Received);
    }

    [Fact]
    public async Task Should_Restore_Source_Without_Box_When_Destination_Box_Cancels_Sent_Transfer()
    {
        var destination = await ArrangeBoxAsync();
        var sourceBranch = await ArrangeBranchAsync(destination.TenantId);
        var definition = await ArrangeDefinitionAsync(destination);
        var transfer = await ArrangeSentTransferAsync(destination, sourceBranch, definition, quantity: 3m);

        transfer.Cancel(DateTime.Now);
        await IngestAsync(destination, SyncEventTypes.StockTransfer, transfer, 1);

        var card = await CardOfAsync(destination.TenantId, definition.Id, sourceBranch);
        card.ShouldNotBeNull();
        card.CurrentStock.ShouldBe(3m);
        (await FlagsAsync(destination.TenantId, transfer.Id)).ShouldBeEmpty();
    }

    [Fact]
    public async Task Should_Not_Write_Source_Card_When_Destination_Box_Cancels_And_Source_Is_Boxed()
    {
        var destination = await ArrangeBoxAsync();
        var source = await ArrangeBoxAsync(destination.TenantId);
        await AssignAuthorityAsync(source);
        var definition = await ArrangeDefinitionAsync(destination);
        var transfer = await ArrangeSentTransferAsync(destination, source.BranchId, definition, quantity: 3m);

        transfer.Cancel(DateTime.Now);
        await IngestAsync(destination, SyncEventTypes.StockTransfer, transfer, 1);

        (await CloudAsync<StockTransfer>(destination.TenantId, transfer.Id))!.Status.ShouldBe(StockTransferStatus.Cancelled);
        (await CardOfAsync(destination.TenantId, definition.Id, source.BranchId)).ShouldBeNull();
    }

    [Fact]
    public async Task Should_Not_Flag_When_Destination_Box_Cancels_And_Source_Is_Boxed()
    {
        var destination = await ArrangeBoxAsync();
        var source = await ArrangeBoxAsync(destination.TenantId);
        await AssignAuthorityAsync(source);
        var definition = await ArrangeDefinitionAsync(destination);
        var transfer = await ArrangeSentTransferAsync(destination, source.BranchId, definition, quantity: 3m);

        transfer.Cancel(DateTime.Now);
        await IngestAsync(destination, SyncEventTypes.StockTransfer, transfer, 1);

        (await FlagsAsync(destination.TenantId, transfer.Id)).ShouldBeEmpty();
    }

    [Fact]
    public async Task Should_Write_Box_Cancellation_Time_When_Destination_Box_Cancels()
    {
        var destination = await ArrangeBoxAsync();
        var sourceBranch = await ArrangeBranchAsync(destination.TenantId);
        var definition = await ArrangeDefinitionAsync(destination);
        var transfer = await ArrangeSentTransferAsync(destination, sourceBranch, definition, quantity: 3m);
        var cancelledAt = new DateTime(2026, 10, 3, 14, 25, 0);

        transfer.Cancel(cancelledAt);
        await IngestAsync(destination, SyncEventTypes.StockTransfer, transfer, 1);

        (await CloudAsync<StockTransfer>(destination.TenantId, transfer.Id))!.CancelledAt.ShouldBe(cancelledAt);
    }

    /* ========================================
     * YARDIMCILAR
     * ======================================== */

    private async Task IngestAsync(Box box, string type, object entity, long seq, Action<BootstrapRow>? tamper = null)
    {
        var body = await BodyAsync(entity, box.TenantId);
        tamper?.Invoke(body);
        var result = await Ingest.SubmitAsync(Event(box, type, ((Volo.Abp.Domain.Entities.IEntity<Guid>)entity).Id, seq, body));
        result.Error.ShouldBeNull();
        result.Accepted.ShouldBeTrue();
    }

    private static void SetLineId(BootstrapRow body, int id)
    {
        foreach (var line in body.Owned["Lines"])
        {
            line.Values["Id"] = JsonSerializer.SerializeToElement(id);
        }
    }

    private StockCount Count(Box box, params (Guid CardId, decimal Theoretical)[] lines)
    {
        StockCount count;
        using (GetRequiredService<ICurrentTenant>().Change(box.TenantId))
        {
            count = new StockCount(Guid.NewGuid(), box.BranchId, $"SC-{Guid.NewGuid():N}"[..12], isFullCount: false);
        }

        count.Start(lines.Select(x => (x.CardId, x.Theoretical, 2m)), DateTime.Now);
        return count;
    }

    private StockTransfer Transfer(Box box, Guid source, Guid destination)
    {
        using (GetRequiredService<ICurrentTenant>().Change(box.TenantId))
        {
            return new StockTransfer(Guid.NewGuid(), source, destination, $"TR-{Guid.NewGuid():N}"[..12]);
        }
    }

    private SupplierReturn Return(Box box, Supplier supplier, GoodsReceipt receipt, Guid receiptLineKey, Guid definitionId,
        int localReceiptLineId)
    {
        SupplierReturn supplierReturn;
        using (GetRequiredService<ICurrentTenant>().Change(box.TenantId))
        {
            supplierReturn = new SupplierReturn(Guid.NewGuid(), receipt.Id, supplier.Id, box.BranchId, DateTime.Now,
                $"IAD-{Guid.NewGuid():N}"[..12]);
        }

        supplierReturn.AddLine(localReceiptLineId, receiptLineKey, definitionId, 1m, "kg", 10m,
            SupplierReturnReasonType.Damaged, null);
        return supplierReturn;
    }

    /// <summary>Bulutta kutusu olmayan bir şube.</summary>
    private async Task<Guid> ArrangeBranchAsync(Guid tenantId)
    {
        var branchId = Guid.NewGuid();
        using (GetRequiredService<ICurrentTenant>().Change(tenantId))
        {
            await WithUow(() => GetRequiredService<OrganizationUnitManager>().CreateAsync(
                new OrganizationUnit(branchId, $"Kutusuz şube {branchId:N}", tenantId: tenantId)));
        }

        return branchId;
    }

    private async Task AssignAuthorityAsync(Box box)
    {
        using (GetRequiredService<ICurrentTenant>().Change(box.TenantId))
        {
            await WithUnfilteredUow(() => GetRequiredService<BranchOperationStateManager>()
                .AssignBranchAuthorityAsync(box.BranchId, box.BoxId));
        }
    }

    private async Task<IngredientDefinition> ArrangeDefinitionAsync(Box box)
    {
        var code = Guid.NewGuid().ToString("N")[..8];
        IngredientDefinition definition = null!;
        using (GetRequiredService<ICurrentTenant>().Change(box.TenantId))
        {
            await WithUow(async () =>
            {
                definition = new IngredientDefinition(Guid.NewGuid(), $"Envanter {code}", $"ENV-{code}",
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
                card = new Ingredient(IngredientStockCardId.Create(box.TenantId, definition.Id, box.BranchId), definition.Id, 2m)
                    { OrganizationUnitId = box.BranchId };
                card.AdjustStock(stock, "Açılış stoğu");
                await GetRequiredService<IRepository<Ingredient, Guid>>().InsertAsync(card, autoSave: true);
            });
        }

        return card;
    }

    private async Task<Supplier> ArrangeSupplierAsync(Box box)
    {
        var code = Guid.NewGuid().ToString("N")[..8];
        Supplier supplier = null!;
        using (GetRequiredService<ICurrentTenant>().Change(box.TenantId))
        {
            await WithUow(async () =>
            {
                supplier = new Supplier(Guid.NewGuid(), $"Tedarikçi {code}", "1234567890", $"TED-{code}");
                await GetRequiredService<IRepository<Supplier, Guid>>().InsertAsync(supplier, autoSave: true);
            });
        }

        return supplier;
    }

    /// <summary>Bulutun hazırladığı satınalma siparişi; gönderim isteğe bağlı.</summary>
    private async Task<PurchaseOrder> ArrangePurchaseOrderAsync(Box box, Supplier supplier, bool send,
        IngredientDefinition? definition = null)
    {
        PurchaseOrder order = null!;
        using (GetRequiredService<ICurrentTenant>().Change(box.TenantId))
        using (AsCloudWrite())
        {
            await WithUow(async () =>
            {
                order = new PurchaseOrder(Guid.NewGuid(), box.BranchId, supplier.Id, $"SA-{Guid.NewGuid():N}"[..12], DateTime.Now, "TRY");
                if (definition != null)
                {
                    order.AddLine(definition.Id, 5m, "kg", 10m, 0m);
                }

                if (send)
                {
                    order.SubmitForApproval();
                    order.Approve(box.UserId, DateTime.Now);
                    order.MarkAsSent();
                }

                await GetRequiredService<IRepository<PurchaseOrder, Guid>>().InsertAsync(order, autoSave: true);
            });
        }

        return (await CloudAsync<PurchaseOrder>(box.TenantId, order.Id))!;
    }

    /// <summary>Bulutta duran gönderilmiş sipariş ve ona yapılmış tek satırlı mal kabul.</summary>
    private async Task<(Supplier Supplier, IngredientDefinition Definition, GoodsReceipt Receipt)> ArrangeReceiptAsync(Box box)
    {
        var supplier = await ArrangeSupplierAsync(box);
        var definition = await ArrangeDefinitionAsync(box);
        var order = await ArrangePurchaseOrderAsync(box, supplier, send: true, definition);
        GoodsReceipt receipt = null!;
        using (GetRequiredService<ICurrentTenant>().Change(box.TenantId))
        using (AsCloudWrite())
        {
            await WithUow(async () =>
            {
                receipt = new GoodsReceipt(Guid.NewGuid(), order.Id, box.BranchId, DateTime.Now, $"IRS-{Guid.NewGuid():N}"[..12]);
                receipt.AddLine(order.Lines.Single().Id, definition.Id, 5m, "kg", 10m, 0m, false, 10m);
                await GetRequiredService<IRepository<GoodsReceipt, Guid>>().InsertAsync(receipt, autoSave: true);
            });
        }

        return (supplier, definition, (await CloudAsync<GoodsReceipt>(box.TenantId, receipt.Id))!);
    }

    /// <summary>Bulutta duran, kaynak şubeden gönderilmiş tek satırlı transfer.</summary>
    private async Task<StockTransfer> ArrangeSentTransferAsync(Box destination, Guid source, IngredientDefinition definition,
        decimal quantity)
    {
        var transfer = Transfer(destination, source, destination.BranchId);
        transfer.AddLines(new[] { (definition.Id, quantity, "kg") });
        transfer.Send(destination.UserId, DateTime.Now, new Dictionary<Guid, decimal> { [definition.Id] = 4m });
        using (GetRequiredService<ICurrentTenant>().Change(destination.TenantId))
        using (AsCloudWrite())
        {
            await WithUow(() => GetRequiredService<IRepository<StockTransfer, Guid>>().InsertAsync(transfer, autoSave: true));
        }

        return (await CloudAsync<StockTransfer>(destination.TenantId, transfer.Id))!;
    }

    private async Task<Ingredient?> CardOfAsync(Guid tenantId, Guid definitionId, Guid branchId) =>
        await CloudAsync<Ingredient>(tenantId, IngredientStockCardId.Create(tenantId, definitionId, branchId));
}
