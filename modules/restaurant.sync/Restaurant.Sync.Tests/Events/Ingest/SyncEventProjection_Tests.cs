using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;
using Microsoft.Extensions.Options;
using Restaurant.Inventory.Entities;
using Restaurant.Shared.Entities;
using Restaurant.Sync.Bootstrap;
using Restaurant.Sync.BranchCommands;
using Restaurant.Sync.Entities;
using Restaurant.Sync.Events;
using Shouldly;
using Volo.Abp.Domain.Repositories;
using Volo.Abp.MultiTenancy;
using Xunit;
using OrderEntity = Restaurant.Order.Entities.Order;

namespace Restaurant.Sync.Tests.Events.Ingest;

/// <summary>
/// Projeksiyon kutunun durumunu aynen yazar: denetim alanları kutudaki değerdir, satırlar satır
/// anahtarıyla eşlenir, fiyat yeniden hesaplanmaz. Sahiplik bulutun otoritesidir; kapanan aggregate
/// sahipliği bırakır. Satır anahtarı olmayan envanter belgeleri bu işte bekletilir.
/// </summary>
public class SyncEventProjection_Tests : SyncEventIngestTestBase
{
    private static readonly DateTime BoxCreatedAt = new(2026, 10, 1, 9, 15, 0, DateTimeKind.Utc);
    private static readonly DateTime BoxModifiedAt = new(2026, 10, 1, 9, 45, 0, DateTimeKind.Utc);

    /* AC-46 */

    [Fact]
    public async Task The_projected_aggregate_should_keep_the_box_creator_and_creation_time()
    {
        var box = await ArrangeBoxAsync();
        var order = NewOrder(box);
        var creatorId = Guid.NewGuid();

        await ApplyAsync(box, order, 1, new Dictionary<string, object?>
        {
            ["CreationTime"] = BoxCreatedAt, ["CreatorId"] = creatorId
        });

        var stored = (await CloudAsync<OrderEntity>(box.TenantId, order.Id))!;
        stored.CreationTime.ShouldBe(BoxCreatedAt);
        stored.CreatorId.ShouldBe(creatorId);
    }

    /* AC-47 */

    [Fact]
    public async Task The_projected_aggregate_should_keep_the_box_last_modifier_and_modification_time()
    {
        var box = await ArrangeBoxAsync();
        var order = NewOrder(box);
        var modifierId = Guid.NewGuid();
        await ApplyAsync(box, order, 1);
        order.UpdateLineQuantity(order.Lines.Single(), 2m);

        await ApplyAsync(box, order, 2, new Dictionary<string, object?>
        {
            ["LastModificationTime"] = BoxModifiedAt, ["LastModifierId"] = modifierId
        });

        var stored = (await CloudAsync<OrderEntity>(box.TenantId, order.Id))!;
        stored.LastModificationTime.ShouldBe(BoxModifiedAt);
        stored.LastModifierId.ShouldBe(modifierId);
    }

    /* AC-48 */

    [Fact]
    public async Task Order_lines_should_be_matched_by_line_key_and_updated_in_place()
    {
        var box = await ArrangeBoxAsync();
        var order = NewOrder(box);
        await ApplyAsync(box, order, 1);
        var cloudLineId = (await CloudAsync<OrderEntity>(box.TenantId, order.Id))!.Lines.Single().Id;

        order.UpdateLineQuantity(order.Lines.Single(), 4m);
        await ApplyAsync(box, order, 2);

        var line = (await CloudAsync<OrderEntity>(box.TenantId, order.Id))!.Lines.Single();
        line.Quantity.ShouldBe(4m);
        line.LineKey.ShouldBe(order.Lines.Single().LineKey);
        line.Id.ShouldBe(cloudLineId);
    }

    /* AC-49 */

    [Fact]
    public async Task A_line_missing_from_the_body_should_be_deleted_in_the_cloud()
    {
        var box = await ArrangeBoxAsync();
        var order = NewOrder(box);
        var removed = order.AddLine(Guid.NewGuid(), quantity: 1, unitPrice: 5m, taxRate: 0);
        await ApplyAsync(box, order, 1);

        order.RemoveLine(removed);
        await ApplyAsync(box, order, 2);

        var lines = (await CloudAsync<OrderEntity>(box.TenantId, order.Id))!.Lines;
        lines.Count.ShouldBe(1);
        lines.ShouldNotContain(x => x.LineKey == removed.LineKey);
    }

    /* AC-52 */

    [Fact]
    public async Task Projection_should_not_recalculate_price_tax_or_cost()
    {
        var box = await ArrangeBoxAsync();
        var order = new OrderEntity(Guid.NewGuid(), box.BranchId, $"OLAY-{Guid.NewGuid():N}"[..20]) { TenantId = box.TenantId };
        order.AcquireOwnership(box.BranchId, DateTime.UtcNow, 0);
        order.AddLine(Guid.NewGuid(), quantity: 3, unitPrice: 99.99m, taxRate: 7m, unitCost: 1.23m);

        await ApplyAsync(box, order, 1);

        var line = (await CloudAsync<OrderEntity>(box.TenantId, order.Id))!.Lines.Single();
        line.UnitPrice.ShouldBe(99.99m);
        line.TaxRate.ShouldBe(7m);
        line.UnitCost.ShouldBe(1.23m);
        line.LineTotal.ShouldBe(order.Lines.Single().LineTotal);
    }

    /* AC-53a */

    [Fact]
    public async Task A_closed_order_should_release_branch_ownership()
    {
        var box = await ArrangeBoxAsync();
        var order = NewOrder(box);
        await ApplyAsync(box, order, 1);

        order.DeliverLinesDirectly(order.Lines.ToList(), DateTime.UtcNow);
        order.AddPayment(Restaurant.Order.PaymentType.Cash, order.TotalAmount, 0m, DateTime.UtcNow);
        order.Close(DateTime.UtcNow);
        await ApplyAsync(box, order, 2);

        (await CloudAsync<OrderEntity>(box.TenantId, order.Id))!.OwnerOrganizationUnitId.ShouldBeNull();
    }

    /* AC-53b */

    [Fact]
    public async Task A_cancelled_order_should_release_branch_ownership()
    {
        var box = await ArrangeBoxAsync();
        var order = NewOrder(box);
        await ApplyAsync(box, order, 1);

        order.Cancel(null, null, DateTime.UtcNow);
        await ApplyAsync(box, order, 2);

        (await CloudAsync<OrderEntity>(box.TenantId, order.Id))!.OwnerOrganizationUnitId.ShouldBeNull();
    }

    /* AC-53c */

    [Fact]
    public async Task A_closed_cash_session_should_release_branch_ownership()
    {
        var box = await ArrangeBoxAsync();
        var session = new CashSession(Guid.NewGuid(), box.BranchId, box.UserId, 100m, DateTime.UtcNow, box.UserId);
        session.AcquireOwnership(box.BranchId, DateTime.UtcNow, 0);
        await ApplyAsync(box, session, SyncEventTypes.CashSession, 1);

        session.Close(100m, 100m, DateTime.UtcNow, box.UserId);
        await ApplyAsync(box, session, SyncEventTypes.CashSession, 2);

        (await CloudAsync<CashSession>(box.TenantId, session.Id))!.OwnerOrganizationUnitId.ShouldBeNull();
    }

    /* AC-53d */

    [Fact]
    public async Task A_closed_business_day_should_release_branch_ownership()
    {
        var box = await ArrangeBoxAsync();
        var day = new BusinessDay(Guid.NewGuid(), box.BranchId, DateOnly.FromDateTime(DateTime.UtcNow), DateTime.UtcNow, box.UserId);
        day.AcquireOwnership(box.BranchId, DateTime.UtcNow, 0);
        await ApplyAsync(box, day, SyncEventTypes.BusinessDay, 1);

        day.Close(DateTime.UtcNow, box.UserId);
        await ApplyAsync(box, day, SyncEventTypes.BusinessDay, 2);

        (await CloudAsync<BusinessDay>(box.TenantId, day.Id))!.OwnerOrganizationUnitId.ShouldBeNull();
    }

    /* AC-54 */

    [Fact]
    public async Task An_open_order_should_keep_branch_ownership()
    {
        var box = await ArrangeBoxAsync();
        var order = NewOrder(box);

        await ApplyAsync(box, order, 1);

        (await CloudAsync<OrderEntity>(box.TenantId, order.Id))!.OwnerOrganizationUnitId.ShouldBe(box.BranchId);
    }

    /* AC-55 */

    [Fact]
    public async Task An_event_caused_by_this_boxs_central_command_should_complete_it()
    {
        var box = await ArrangeBoxAsync();
        var commandId = await QueueDeliveredCommandAsync(box, box.BranchId, box.BoxId);
        var order = NewOrder(box);

        var result = await Ingest.SubmitAsync(Event(box, SyncEventTypes.Order, order.Id, 1, await BodyAsync(order, box.TenantId), causationId: commandId));

        result.Error.ShouldBeNull();
        result.Accepted.ShouldBeTrue();
        (await CommandAsync(box.TenantId, commandId)).Status.ShouldBe(BranchCommandStatus.Completed);
    }

    /* AC-56 */

    [Fact]
    public async Task An_event_caused_by_another_branchs_central_command_should_be_rejected_permanently()
    {
        var box = await ArrangeBoxAsync();
        var other = await ArrangeBoxAsync(box.TenantId);
        var commandId = await QueueDeliveredCommandAsync(box, other.BranchId, other.BoxId);
        var order = NewOrder(box);

        var result = await Ingest.SubmitAsync(Event(box, SyncEventTypes.Order, order.Id, 1, await BodyAsync(order, box.TenantId), causationId: commandId));

        result.IsPermanentFailure.ShouldBeTrue();
        result.Error.ShouldBe(SyncErrorCodes.BranchCommandScopeMismatch);
        (await CloudAsync<OrderEntity>(box.TenantId, order.Id)).ShouldBeNull();
    }

    /* AC-56a */

    [Fact]
    public async Task A_newly_inserted_aggregate_should_take_ownership_fields_from_the_body()
    {
        var box = await ArrangeBoxAsync();
        var order = NewOrder(box);

        await ApplyAsync(box, order, 1);

        var stored = (await CloudAsync<OrderEntity>(box.TenantId, order.Id))!;
        stored.OwnerOrganizationUnitId.ShouldBe(box.BranchId);
        stored.OwnershipVersion.ShouldBe(order.OwnershipVersion);
        stored.OwnershipAcquiredAt.ShouldBe(order.OwnershipAcquiredAt);
    }

    /* AC-56b */

    [Fact]
    public async Task Updating_an_existing_aggregate_should_keep_the_cloud_ownership_fields()
    {
        var box = await ArrangeBoxAsync();
        var order = NewOrder(box);
        await ApplyAsync(box, order, 1);
        var cloudVersion = (await CloudAsync<OrderEntity>(box.TenantId, order.Id))!.OwnershipVersion;

        order.UpdateLineQuantity(order.Lines.Single(), 2m);
        await ApplyAsync(box, order, 2, new Dictionary<string, object?>
        {
            ["OwnershipVersion"] = 99L, ["OwnershipAcquiredAt"] = BoxModifiedAt
        });

        var stored = (await CloudAsync<OrderEntity>(box.TenantId, order.Id))!;
        stored.OwnershipVersion.ShouldBe(cloudVersion);
        stored.OwnershipAcquiredAt.ShouldNotBe(BoxModifiedAt);
        stored.Lines.Single().Quantity.ShouldBe(2m);
    }

    /* AC-56c */

    [Fact]
    public async Task An_event_for_an_order_transferred_to_another_branch_should_hold_and_flag_ownership()
    {
        var box = await ArrangeBoxAsync();
        var order = NewOrder(box);
        await ApplyAsync(box, order, 1);
        await TransferOwnershipAsync(box.TenantId, order.Id, Guid.NewGuid());

        order.UpdateLineQuantity(order.Lines.Single(), 7m);
        var result = await Ingest.SubmitAsync(Event(box, SyncEventTypes.Order, order.Id, 2, await BodyAsync(order, box.TenantId)));

        result.IsPermanentFailure.ShouldBeFalse();
        result.Error.ShouldBe(SyncErrorCodes.EventOwnershipMismatch);
        (await CloudAsync<OrderEntity>(box.TenantId, order.Id))!.Lines.Single().Quantity.ShouldBe(1m);
        (await FlagsAsync(box.TenantId, order.Id)).Single().Kind.ShouldBe(SyncExceptionKind.Ownership);
    }

    /* AC-57a */

    [Fact]
    public async Task Inventory_documents_without_line_keys_should_be_held_flagged_and_not_written()
    {
        var box = await ArrangeBoxAsync();
        var now = DateTime.UtcNow;
        var documents = new (string Type, object Entity, Guid Id)[]
        {
            Doc(SyncEventTypes.GoodsReceipt, new GoodsReceipt(Guid.NewGuid(), Guid.NewGuid(), box.BranchId, now, "GR-1")),
            Doc(SyncEventTypes.SupplierReturn, new SupplierReturn(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), box.BranchId, now, "SR-1")),
            Doc(SyncEventTypes.StockCount, new StockCount(Guid.NewGuid(), box.BranchId, "SC-1", isFullCount: false)),
            Doc(SyncEventTypes.StockTransfer, new StockTransfer(Guid.NewGuid(), box.BranchId, Guid.NewGuid(), "ST-1")),
            Doc(SyncEventTypes.ProductionOrder, new ProductionOrder(Guid.NewGuid(), box.BranchId, Guid.NewGuid(), Guid.NewGuid(), "PO-1", now, 1m, 1m, "adet", "TRY"))
        };

        foreach (var (type, entity, id) in documents)
        {
            var result = await Ingest.SubmitAsync(Event(box, type, id, 1, await BodyAsync(entity, box.TenantId)));

            result.IsPermanentFailure.ShouldBeFalse(type);
            result.Error.ShouldBe(SyncErrorCodes.EventLineKeyMissing, type);
            (await FlagsAsync(box.TenantId, id)).Single().Kind.ShouldBe(SyncExceptionKind.MissingLineKey, type);
        }

        (await CloudAsync<GoodsReceipt>(box.TenantId, documents[0].Id)).ShouldBeNull();
        (await CloudAsync<SupplierReturn>(box.TenantId, documents[1].Id)).ShouldBeNull();
        (await CloudAsync<StockCount>(box.TenantId, documents[2].Id)).ShouldBeNull();
        (await CloudAsync<StockTransfer>(box.TenantId, documents[3].Id)).ShouldBeNull();
        (await CloudAsync<ProductionOrder>(box.TenantId, documents[4].Id)).ShouldBeNull();
    }

    /* AC-43: eski şema sürümündeki gövde yükseltilir ve bugünkü modele yansıtılır. */

    [Fact]
    public async Task An_older_schema_version_should_be_upcast_and_projected()
    {
        var box = await ArrangeBoxAsync();
        var order = NewOrder(box);
        var current = await BodyAsync(order, box.TenantId);

        // v1 gövdesinde sipariş numarası eski adla gelir; v2 bugünkü modeldir.
        var v1 = new BootstrapRow();
        foreach (var (name, value) in current.Values)
        {
            v1.Values[name == "OrderNumber" ? "Number" : name] = value;
        }

        foreach (var (name, children) in current.Owned)
        {
            v1.Owned[name] = children;
        }

        var options = new SyncEventOptions();
        options.AddEventType(SyncEventTypes.Order, typeof(OrderEntity), currentVersion: 2);
        options.AddUpcaster(new RenameUpcaster(SyncEventTypes.Order, 1, "Number", "OrderNumber"));
        var reader = new SyncEventReader(Options.Create(options),
            new SyncEventUpcasterChain(Options.Create(options), Microsoft.Extensions.Logging.Abstractions.NullLogger<SyncEventUpcasterChain>.Instance));

        await WithUnfilteredUow(async () =>
        {
            using var tenant = GetRequiredService<ICurrentTenant>().Change(box.TenantId);
            var dbContext = await BootstrapDbContextResolver.GetDbContextAsync(ServiceProvider, typeof(OrderEntity));
            var @event = new SyncEvent
            {
                Envelope = new SyncEventEnvelope
                {
                    EventId = Guid.NewGuid(), StreamId = $"Order/{order.Id}", StreamSeq = 1, EventType = SyncEventTypes.Order,
                    SchemaVersion = 1, OccurredAt = DateTime.UtcNow, BoxId = box.BoxId, TenantId = box.TenantId,
                    OrganizationUnitId = box.BranchId, PayloadHash = SyncEventPayloadHasher.Compute(v1)
                },
                Body = v1
            };

            var decision = reader.Read(@event, dbContext.Model);
            decision.Outcome.ShouldBe(SyncEventReadOutcome.Applicable);

            // Projektörün sözleşmesi: çağıran projeksiyon bağlamını açar.
            using var projection = Restaurant.Shared.Sync.SyncProjectionScope.Begin();
            var outcome = SyncEventProjector.Project(dbContext, dbContext.Model.FindEntityType(typeof(OrderEntity))!,
                decision.Body!, box.BranchId, new HashSet<Type> { typeof(OrderEntity) });
            outcome.Outcome.ShouldBe(SyncEventReadOutcome.Applicable);
            await dbContext.SaveChangesAsync();
        });

        (await CloudAsync<OrderEntity>(box.TenantId, order.Id))!.OrderNumber.ShouldBe(order.OrderNumber);
    }

    /* ========================================
     * YARDIMCILAR
     * ======================================== */

    private static (string, object, Guid) Doc(string type, object entity) =>
        (type, entity, (Guid)entity.GetType().GetProperty("Id")!.GetValue(entity)!);

    private static OrderEntity NewOrder(Box box, bool withLine = true)
    {
        var order = new OrderEntity(Guid.NewGuid(), box.BranchId, $"OLAY-{Guid.NewGuid():N}"[..20]) { TenantId = box.TenantId };
        order.AcquireOwnership(box.BranchId, DateTime.UtcNow, 0);
        if (withLine)
        {
            order.AddLine(Guid.NewGuid(), quantity: 1, unitPrice: 10m, taxRate: 0);
        }

        return order;
    }

    private Task ApplyAsync(Box box, OrderEntity order, long seq, IDictionary<string, object?>? overrides = null) =>
        ApplyAsync(box, order, SyncEventTypes.Order, seq, overrides);

    private async Task ApplyAsync(Box box, object entity, string type, long seq, IDictionary<string, object?>? overrides = null)
    {
        var id = (Guid)entity.GetType().GetProperty("Id")!.GetValue(entity)!;
        var result = await Ingest.SubmitAsync(Event(box, type, id, seq, await BodyAsync(entity, box.TenantId, overrides)));
        result.Error.ShouldBeNull();
        result.Accepted.ShouldBeTrue();
    }

    private async Task<Guid> QueueDeliveredCommandAsync(Box box, Guid branchId, Guid boxId)
    {
        var command = new BranchCommand(
            Guid.NewGuid(), branchId, boxId, 1, "CreateStockCount", BranchCommandConsts.ProtocolVersion,
            "{}", "HASH", $"idem-{Guid.NewGuid():N}", Guid.NewGuid(), Guid.NewGuid(), null, null,
            DateTime.UtcNow.AddDays(-1), null) { TenantId = box.TenantId };
        command.MarkDelivered(DateTime.UtcNow);

        using (GetRequiredService<ICurrentTenant>().Change(box.TenantId))
        {
            await WithUnfilteredUow(() => GetRequiredService<IRepository<BranchCommand, Guid>>().InsertAsync(command, autoSave: true));
        }

        return command.Id;
    }

    private async Task<BranchCommand> CommandAsync(Guid tenantId, Guid commandId)
    {
        BranchCommand result = null!;
        using (GetRequiredService<ICurrentTenant>().Change(tenantId))
        {
            await WithUnfilteredUow(async () =>
                result = await GetRequiredService<IRepository<BranchCommand, Guid>>().GetAsync(commandId));
        }

        return result;
    }

    private async Task TransferOwnershipAsync(Guid tenantId, Guid orderId, Guid targetBranchId)
    {
        using (GetRequiredService<ICurrentTenant>().Change(tenantId))
        {
            await WithUnfilteredUow(async () =>
            {
                var orders = GetRequiredService<IRepository<OrderEntity, Guid>>();
                var order = await orders.GetAsync(orderId);
                // Test host'u kutu yakalayıcısını da yükler; yakalayıcı şube bağlamı ister.
                var currentOu = GetRequiredService<Restaurant.Shared.Data.ICurrentOrganizationUnit>();
                var previous = currentOu.Id;
                currentOu.Change(order.OrganizationUnitId);
                try
                {
                    order.TransferOwnership(targetBranchId, DateTime.UtcNow, order.OwnershipVersion);
                    await orders.UpdateAsync(order, autoSave: true);
                }
                finally
                {
                    currentOu.Change(previous);
                }
            });
        }
    }

    private sealed class RenameUpcaster(string eventType, int fromVersion, string from, string to) : ISyncEventUpcaster
    {
        public string EventType => eventType;

        public int FromVersion => fromVersion;

        public BootstrapRow Upcast(BootstrapRow row)
        {
            if (row.Values.Remove(from, out var value))
            {
                row.Values[to] = value;
            }

            return row;
        }
    }
}
