using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;
using Microsoft.Extensions.Options;
using Restaurant.Devices.Services;
using Restaurant.Order;
using Restaurant.Order.Entities;
using Restaurant.Sync.Bootstrap;
using Restaurant.Sync.Entities;
using Restaurant.Sync.Events;
using Shouldly;
using Volo.Abp.Data;
using Volo.Abp.MultiTenancy;
using Xunit;
using OrderEntity = Restaurant.Order.Entities.Order;

namespace Restaurant.Sync.Tests.Events.Ingest;

/// <summary>
/// Bulut alımı: kalıcı ret yalnız zarf, kutu kimliği ve bütünlük (ve kiracı/şube sınırı, aynı
/// kimlikle farklı olay) içindir; sıra boşluğu, bağlı kayıt eksikliği ve bekletme kutuya "yeniden
/// dene" der. İş kuralı açısından tutarsız durum reddedilmez.
/// </summary>
public class SyncEventIngest_Tests : SyncEventIngestTestBase
{
    /* AC-29 */

    [Fact]
    public async Task A_valid_event_should_be_accepted_and_written_to_cloud_tables()
    {
        var box = await ArrangeBoxAsync();
        var order = NewOrder(box);

        var result = await Ingest.SubmitAsync(Event(box, SyncEventTypes.Order, order.Id, 1, await BodyAsync(order, box.TenantId)));

        result.Error.ShouldBeNull();
        result.Accepted.ShouldBeTrue();
        var stored = await CloudAsync<OrderEntity>(box.TenantId, order.Id);
        stored.ShouldNotBeNull();
        stored.OrderNumber.ShouldBe(order.OrderNumber);
        stored.Lines.Count.ShouldBe(1);
    }

    /* AC-30 */

    [Fact]
    public async Task An_event_with_an_empty_envelope_field_should_be_rejected_permanently()
    {
        var box = await ArrangeBoxAsync();
        var order = NewOrder(box);
        var input = Event(box, SyncEventTypes.Order, order.Id, 1, await BodyAsync(order, box.TenantId));
        input.StreamSeq = null;

        var result = await Ingest.SubmitAsync(input);

        result.IsPermanentFailure.ShouldBeTrue();
        result.Error.ShouldBe(SyncErrorCodes.EventEnvelopeInvalid);
    }

    [Fact]
    public async Task An_event_whose_stream_does_not_name_the_body_aggregate_should_be_rejected_permanently_and_write_nothing()
    {
        var box = await ArrangeBoxAsync();
        var order = NewOrder(box);
        var input = Event(box, SyncEventTypes.Order, order.Id, 1, await BodyAsync(order, box.TenantId));
        input.StreamId = $"{SyncEventTypes.Order}/{Guid.NewGuid()}";

        var result = await Ingest.SubmitAsync(input);

        result.IsPermanentFailure.ShouldBeTrue();
        result.Error.ShouldBe(SyncErrorCodes.EventEnvelopeInvalid);
        (await CloudAsync<OrderEntity>(box.TenantId, order.Id)).ShouldBeNull();
    }

    [Fact]
    public async Task An_event_with_an_oversized_stream_id_should_be_rejected_permanently()
    {
        var box = await ArrangeBoxAsync();
        var input = await OrderEventAsync(box);
        input.StreamId += new string('x', SyncEventOutbox.MaxStreamIdLength);

        var result = await Ingest.SubmitAsync(input);

        result.IsPermanentFailure.ShouldBeTrue();
        result.Error.ShouldBe(SyncErrorCodes.EventEnvelopeInvalid);
    }

    /* AC-31a … AC-31e */

    [Fact]
    public async Task An_event_from_an_unknown_box_should_be_rejected_permanently()
    {
        var box = await ArrangeBoxAsync();
        var input = await OrderEventAsync(box);
        input.BoxId = Guid.NewGuid();

        await ShouldBeBoxRejectedAsync(input);
    }

    [Fact]
    public async Task An_event_from_a_revoked_box_should_be_rejected_permanently()
    {
        var box = await ArrangeBoxAsync();
        var input = await OrderEventAsync(box);
        using (GetRequiredService<ICurrentTenant>().Change(box.TenantId))
        {
            await WithUnfilteredUow(() => GetRequiredService<BranchBoxManager>().EmergencyRevokeAsync(box.BoxId, "kutu çalındı"));
        }

        await ShouldBeBoxRejectedAsync(input);
    }

    [Fact]
    public async Task An_event_with_an_invalid_credential_should_be_rejected_permanently()
    {
        var box = await ArrangeBoxAsync();
        var input = await OrderEventAsync(box);
        input.Credential = "yanlis";

        await ShouldBeBoxRejectedAsync(input);
    }

    [Fact]
    public async Task An_event_whose_envelope_tenant_differs_from_the_box_should_be_rejected_permanently()
    {
        var box = await ArrangeBoxAsync();
        var input = await OrderEventAsync(box);
        input.TenantId = Guid.NewGuid();

        await ShouldBeBoxRejectedAsync(input);
    }

    [Fact]
    public async Task An_event_whose_envelope_branch_differs_from_the_box_should_be_rejected_permanently()
    {
        var box = await ArrangeBoxAsync();
        var input = await OrderEventAsync(box);
        input.OrganizationUnitId = Guid.NewGuid();

        await ShouldBeBoxRejectedAsync(input);
    }

    /* AC-32 */

    [Fact]
    public async Task An_event_whose_hash_does_not_match_should_be_rejected_permanently()
    {
        var box = await ArrangeBoxAsync();
        var input = await OrderEventAsync(box);
        input.PayloadHash = new string('A', 64);

        var result = await Ingest.SubmitAsync(input);

        result.IsPermanentFailure.ShouldBeTrue();
        result.Error.ShouldBe(SyncErrorCodes.EventPayloadHashMismatch);
    }

    /* AC-33a, AC-33b */

    [Fact]
    public async Task An_event_whose_body_tenant_differs_should_be_rejected_permanently_and_write_nothing()
    {
        var box = await ArrangeBoxAsync();
        var order = NewOrder(box);
        var body = await BodyAsync(order, Guid.NewGuid());

        var result = await Ingest.SubmitAsync(Event(box, SyncEventTypes.Order, order.Id, 1, body));

        result.IsPermanentFailure.ShouldBeTrue();
        result.Error.ShouldBe(SyncErrorCodes.EventScopeMismatch);
        (await CloudAsync<OrderEntity>(box.TenantId, order.Id)).ShouldBeNull();
        (await InboxCountAsync(box.TenantId, order.Id)).ShouldBe(0);
    }

    [Fact]
    public async Task An_event_whose_body_branch_differs_should_be_rejected_permanently_and_write_nothing()
    {
        var box = await ArrangeBoxAsync();
        var order = NewOrder(box);
        var body = await BodyAsync(order, box.TenantId, new Dictionary<string, object?> { ["OrganizationUnitId"] = Guid.NewGuid() });

        var result = await Ingest.SubmitAsync(Event(box, SyncEventTypes.Order, order.Id, 1, body));

        result.IsPermanentFailure.ShouldBeTrue();
        result.Error.ShouldBe(SyncErrorCodes.EventScopeMismatch);
        (await CloudAsync<OrderEntity>(box.TenantId, order.Id)).ShouldBeNull();
    }

    /* AC-34 */

    [Fact]
    public async Task A_business_rule_inconsistency_should_not_be_rejected_but_applied()
    {
        var box = await ArrangeBoxAsync();
        // Satırdaki ürün bulutta hiç tanımlı değil; replay bunu reddederdi.
        var order = NewOrder(box);

        var result = await Ingest.SubmitAsync(Event(box, SyncEventTypes.Order, order.Id, 1, await BodyAsync(order, box.TenantId)));

        result.Accepted.ShouldBeTrue();
        (await CloudAsync<OrderEntity>(box.TenantId, order.Id))!.Lines.Single().ProductVariantId
            .ShouldBe(order.Lines.Single().ProductVariantId);
    }

    /* AC-35 */

    [Fact]
    public async Task The_same_event_twice_should_be_accepted_as_duplicate_and_written_once()
    {
        var box = await ArrangeBoxAsync();
        var input = await OrderEventAsync(box);

        (await Ingest.SubmitAsync(input)).Accepted.ShouldBeTrue();
        var second = await Ingest.SubmitAsync(input);

        second.Accepted.ShouldBeTrue();
        second.IsDuplicate.ShouldBeTrue();
        (await InboxCountAsync(box.TenantId, AggregateId(input))).ShouldBe(1);
    }

    /* AC-36 */

    [Fact]
    public async Task The_same_event_id_with_a_different_hash_should_be_rejected_as_conflict()
    {
        var box = await ArrangeBoxAsync();
        var order = NewOrder(box);
        var eventId = Guid.NewGuid();
        (await Ingest.SubmitAsync(Event(box, SyncEventTypes.Order, order.Id, 1, await BodyAsync(order, box.TenantId), eventId)))
            .Accepted.ShouldBeTrue();

        order.SetOrderNumber("BASKA");
        var result = await Ingest.SubmitAsync(Event(box, SyncEventTypes.Order, order.Id, 1, await BodyAsync(order, box.TenantId), eventId));

        result.IsPermanentFailure.ShouldBeTrue();
        result.Error.ShouldBe(SyncErrorCodes.EventConflict);
    }

    /* AC-37, AC-38 */

    [Fact]
    public async Task The_second_event_before_the_first_should_wait_and_be_applied_after_it()
    {
        var box = await ArrangeBoxAsync();
        var order = NewOrder(box);
        var first = Event(box, SyncEventTypes.Order, order.Id, 1, await BodyAsync(order, box.TenantId));
        order.SetOrderNumber("IKINCI");
        var second = Event(box, SyncEventTypes.Order, order.Id, 2, await BodyAsync(order, box.TenantId));

        var early = await Ingest.SubmitAsync(second);
        early.Accepted.ShouldBeFalse();
        early.IsPermanentFailure.ShouldBeFalse();
        early.Error.ShouldBe(SyncErrorCodes.EventSequenceGap);
        (await CloudAsync<OrderEntity>(box.TenantId, order.Id)).ShouldBeNull();

        (await Ingest.SubmitAsync(first)).Accepted.ShouldBeTrue();
        (await Ingest.SubmitAsync(second)).Accepted.ShouldBeTrue();
        (await CloudAsync<OrderEntity>(box.TenantId, order.Id))!.OrderNumber.ShouldBe("IKINCI");
    }

    /* AC-39 */

    [Fact]
    public async Task While_stream_A_waits_on_a_gap_stream_B_should_be_applied()
    {
        var box = await ArrangeBoxAsync();
        var a = NewOrder(box);
        var b = NewOrder(box);

        (await Ingest.SubmitAsync(Event(box, SyncEventTypes.Order, a.Id, 2, await BodyAsync(a, box.TenantId))))
            .Error.ShouldBe(SyncErrorCodes.EventSequenceGap);
        (await Ingest.SubmitAsync(Event(box, SyncEventTypes.Order, b.Id, 1, await BodyAsync(b, box.TenantId))))
            .Accepted.ShouldBeTrue();
    }

    /* AC-39a: iki şubenin aynı akıştaki 1 numaralı olayları birbirinin sırasını bozmaz. */

    [Fact]
    public async Task The_sequence_should_be_kept_per_branch()
    {
        var source = await ArrangeBoxAsync();
        var destination = await ArrangeBoxAsync(source.TenantId);
        var transferId = Guid.NewGuid();
        var transfer = StockTransfer(transferId, source, destination);
        var draft = await BodyAsync(transfer, source.TenantId);
        transfer.Cancel();
        var cancelled = await BodyAsync(transfer, source.TenantId);

        // Kaynak taslağı, hedef iptali yazar; ikisi de kendi şubesinin akışında 1 numaralı olaydır.
        var fromSource = await Ingest.SubmitAsync(Event(source, SyncEventTypes.StockTransfer, transferId, 1, draft));
        var fromDestination = await Ingest.SubmitAsync(Event(destination, SyncEventTypes.StockTransfer, transferId, 1, cancelled));

        fromSource.Error.ShouldBeNull();
        fromDestination.Error.ShouldBeNull();
        (await CloudAsync<Restaurant.Inventory.Entities.StockTransfer>(source.TenantId, transferId))!.Status
            .ShouldBe(Restaurant.Inventory.StockTransferStatus.Cancelled);
    }

    /* AC-39b, AC-39c */

    [Fact]
    public async Task A_payment_whose_order_has_not_arrived_should_wait_and_be_applied_after_it()
    {
        var box = await ArrangeBoxAsync();
        var order = NewOrder(box);
        var payment = order.AddPayment(PaymentType.Cash, 10m, 0m, DateTime.UtcNow);
        var paymentEvent = Event(box, SyncEventTypes.Payment, payment.Id, 1, await BodyAsync(payment, box.TenantId));

        var early = await Ingest.SubmitAsync(paymentEvent);
        early.IsPermanentFailure.ShouldBeFalse();
        early.Error.ShouldBe(SyncErrorCodes.EventDependencyMissing);
        (await CloudAsync<Payment>(box.TenantId, payment.Id)).ShouldBeNull();

        (await Ingest.SubmitAsync(Event(box, SyncEventTypes.Order, order.Id, 1, await BodyAsync(order, box.TenantId)))).Accepted.ShouldBeTrue();
        (await Ingest.SubmitAsync(paymentEvent)).Accepted.ShouldBeTrue();
        (await CloudAsync<Payment>(box.TenantId, payment.Id)).ShouldNotBeNull();
    }

    /* AC-39d */

    [Fact]
    public async Task A_payment_whose_order_belongs_to_another_branch_should_be_rejected_permanently()
    {
        var owner = await ArrangeBoxAsync();
        var other = await ArrangeBoxAsync(owner.TenantId);
        var order = NewOrder(owner);
        (await Ingest.SubmitAsync(Event(owner, SyncEventTypes.Order, order.Id, 1, await BodyAsync(order, owner.TenantId)))).Accepted.ShouldBeTrue();
        var payment = order.AddPayment(PaymentType.Cash, 10m, 0m, DateTime.UtcNow);

        var result = await Ingest.SubmitAsync(Event(other, SyncEventTypes.Payment, payment.Id, 1, await BodyAsync(payment, owner.TenantId)));

        result.IsPermanentFailure.ShouldBeTrue();
        result.Error.ShouldBe(SyncErrorCodes.EventScopeMismatch);
    }

    /* Başka şubenin var olan kaydı, kendi şubesini taşıyan bir gövdeyle ezilemez. */

    [Fact]
    public async Task A_stock_transaction_of_another_branch_should_not_be_overwritten()
    {
        var owner = await ArrangeBoxAsync();
        var other = await ArrangeBoxAsync(owner.TenantId);
        var ingredientId = await InsertIngredientAsync(owner);
        var transaction = new Restaurant.Inventory.Entities.StockTransaction(Guid.NewGuid(), ingredientId, -2m,
            Restaurant.Inventory.StockTransactionType.Sale, 3m, owner.BranchId, notes: "sahibin");
        (await Ingest.SubmitAsync(Event(owner, SyncEventTypes.StockTransaction, transaction.Id, 1,
            await BodyAsync(transaction, owner.TenantId)))).Accepted.ShouldBeTrue();

        var hijack = await BodyAsync(transaction, owner.TenantId, new Dictionary<string, object?>
        {
            ["OrganizationUnitId"] = other.BranchId,
            ["Notes"] = "ezildi"
        });
        var result = await Ingest.SubmitAsync(Event(other, SyncEventTypes.StockTransaction, transaction.Id, 1, hijack));

        result.IsPermanentFailure.ShouldBeTrue();
        result.Error.ShouldBe(SyncErrorCodes.EventScopeMismatch);
        var stored = await CloudAsync<Restaurant.Inventory.Entities.StockTransaction>(owner.TenantId, transaction.Id);
        stored!.OrganizationUnitId.ShouldBe(owner.BranchId);
        stored.Notes.ShouldBe("sahibin");
    }

    [Fact]
    public async Task A_cash_movement_of_another_branch_should_not_be_overwritten()
    {
        var owner = await ArrangeBoxAsync();
        var other = await ArrangeBoxAsync(owner.TenantId);
        var ownerSession = await SubmitCashSessionAsync(owner);
        var otherSession = await SubmitCashSessionAsync(other);
        var movement = new Restaurant.Shared.Entities.CashMovement(Guid.NewGuid(), owner.BranchId, ownerSession,
            Restaurant.Shared.Enums.CashMovementType.CashTopUp, 25m, "sahibin");
        (await Ingest.SubmitAsync(Event(owner, SyncEventTypes.CashMovement, movement.Id, 1,
            await BodyAsync(movement, owner.TenantId)))).Accepted.ShouldBeTrue();

        var hijack = await BodyAsync(movement, owner.TenantId, new Dictionary<string, object?>
        {
            ["OrganizationUnitId"] = other.BranchId,
            ["CashSessionId"] = otherSession,
            ["Amount"] = 1m
        });
        var result = await Ingest.SubmitAsync(Event(other, SyncEventTypes.CashMovement, movement.Id, 1, hijack));

        result.IsPermanentFailure.ShouldBeTrue();
        result.Error.ShouldBe(SyncErrorCodes.EventScopeMismatch);
        var stored = await CloudAsync<Restaurant.Shared.Entities.CashMovement>(owner.TenantId, movement.Id);
        stored!.OrganizationUnitId.ShouldBe(owner.BranchId);
        stored.Amount.ShouldBe(25m);
    }

    [Fact]
    public async Task A_payment_of_another_branch_should_not_be_moved_to_an_own_order()
    {
        var owner = await ArrangeBoxAsync();
        var other = await ArrangeBoxAsync(owner.TenantId);
        var ownerOrder = NewOrder(owner);
        var otherOrder = NewOrder(other);
        (await Ingest.SubmitAsync(Event(owner, SyncEventTypes.Order, ownerOrder.Id, 1, await BodyAsync(ownerOrder, owner.TenantId)))).Accepted.ShouldBeTrue();
        (await Ingest.SubmitAsync(Event(other, SyncEventTypes.Order, otherOrder.Id, 1, await BodyAsync(otherOrder, owner.TenantId)))).Accepted.ShouldBeTrue();
        var payment = ownerOrder.AddPayment(PaymentType.Cash, 10m, 0m, DateTime.UtcNow);
        (await Ingest.SubmitAsync(Event(owner, SyncEventTypes.Payment, payment.Id, 1, await BodyAsync(payment, owner.TenantId)))).Accepted.ShouldBeTrue();

        var hijack = await BodyAsync(payment, owner.TenantId, new Dictionary<string, object?> { ["OrderId"] = otherOrder.Id });
        var result = await Ingest.SubmitAsync(Event(other, SyncEventTypes.Payment, payment.Id, 1, hijack));

        result.IsPermanentFailure.ShouldBeTrue();
        result.Error.ShouldBe(SyncErrorCodes.EventScopeMismatch);
        (await CloudAsync<Payment>(owner.TenantId, payment.Id))!.OrderId.ShouldBe(ownerOrder.Id);
    }

    /* AC-40, AC-41 */

    [Fact]
    public async Task An_event_missing_a_required_field_should_hold_the_stream_and_flag_the_field()
    {
        var box = await ArrangeBoxAsync();
        var order = NewOrder(box);
        var body = await BodyAsync(order, box.TenantId);
        body.Values.Remove("OrderNumber");

        var held = await Ingest.SubmitAsync(Event(box, SyncEventTypes.Order, order.Id, 1, body));

        held.IsPermanentFailure.ShouldBeFalse();
        held.Error.ShouldBe(SyncErrorCodes.EventFieldMissing);
        (await CloudAsync<OrderEntity>(box.TenantId, order.Id)).ShouldBeNull();
        var flag = (await FlagsAsync(box.TenantId, order.Id)).Single();
        flag.Kind.ShouldBe(SyncExceptionKind.FieldMissing);
        flag.Detail!.ShouldContain("OrderNumber");

        var next = await Ingest.SubmitAsync(Event(box, SyncEventTypes.Order, order.Id, 2, await BodyAsync(order, box.TenantId)));
        next.Accepted.ShouldBeFalse();
        (await CloudAsync<OrderEntity>(box.TenantId, order.Id)).ShouldBeNull();
    }

    /* AC-42 */

    [Fact]
    public async Task An_unknown_event_type_should_be_rejected_transiently()
    {
        var box = await ArrangeBoxAsync();
        var input = await OrderEventAsync(box);
        input.EventType = "LoyaltyCard";

        var result = await Ingest.SubmitAsync(input);

        result.IsPermanentFailure.ShouldBeFalse();
        result.Error.ShouldBe(SyncErrorCodes.EventTypeUnknown);
    }

    /* AC-44a */

    [Fact]
    public async Task An_event_by_an_inactive_user_should_be_applied_and_flagged()
    {
        var box = await ArrangeBoxAsync(activeUser: false);
        var input = await OrderEventAsync(box);

        (await Ingest.SubmitAsync(input)).Accepted.ShouldBeTrue();

        var flag = (await FlagsAsync(box.TenantId, AggregateId(input))).Single();
        flag.Kind.ShouldBe(SyncExceptionKind.Actor);
        flag.ErrorCode.ShouldBe(SyncErrorCodes.EventActorInactive);
    }

    /* AC-44b */

    [Fact]
    public async Task An_event_by_an_unknown_user_should_be_applied_and_flagged()
    {
        var box = await ArrangeBoxAsync();
        var order = NewOrder(box);
        var input = Event(box, SyncEventTypes.Order, order.Id, 1, await BodyAsync(order, box.TenantId), actorUserId: Guid.NewGuid());

        (await Ingest.SubmitAsync(input)).Accepted.ShouldBeTrue();

        (await FlagsAsync(box.TenantId, order.Id)).Single().Kind.ShouldBe(SyncExceptionKind.Actor);
    }

    /* AC-45: işaretler komut yolunun hata kaydıyla aynı tabloda; tür alanı ikisini ayırır. */

    [Fact]
    public async Task Reconciliation_flags_should_be_stored_with_command_rejections()
    {
        var box = await ArrangeBoxAsync(activeUser: false);
        var input = await OrderEventAsync(box);

        await Ingest.SubmitAsync(input);

        var flag = (await FlagsAsync(box.TenantId, AggregateId(input))).Single();
        flag.InboxId.ShouldBeNull();
        flag.EventInboxId.ShouldNotBeNull();
        flag.OrganizationUnitId.ShouldBe(box.BranchId);
        flag.Resolved.ShouldBeFalse();
    }

    /* Spec 0011 AC-8 */

    [Fact]
    public async Task Should_Apply_Event_When_Cloud_Has_No_Event_Pipeline_Setting()
    {
        GetRequiredService<Microsoft.Extensions.Configuration.IConfiguration>()["Sync:Events:Enabled"].ShouldBeNull();
        var box = await ArrangeBoxAsync();
        var order = NewOrder(box);

        var result = await Ingest.SubmitAsync(Event(box, SyncEventTypes.Order, order.Id, 1, await BodyAsync(order, box.TenantId)));

        result.Accepted.ShouldBeTrue();
        (await CloudAsync<OrderEntity>(box.TenantId, order.Id)).ShouldNotBeNull();
    }

    /* Spec 0011 AC-24a */

    [Fact]
    public async Task Should_Apply_Later_Event_From_Own_Branch_When_Cloud_Released_Closed_Order()
    {
        var box = await ArrangeBoxAsync();
        var order = NewOrder(box);
        await SubmitAcceptedAsync(box, order, 1);
        order.DeliverLinesDirectly(order.Lines.ToList(), DateTime.UtcNow);
        order.AddPayment(Restaurant.Order.PaymentType.Card, 10m, 0m, DateTime.UtcNow, box.UserId);
        order.Close(DateTime.UtcNow);
        await SubmitAcceptedAsync(box, order, 2);
        (await CloudAsync<OrderEntity>(box.TenantId, order.Id))!.OwnerOrganizationUnitId.ShouldBeNull();

        var result = await Ingest.SubmitAsync(Event(box, SyncEventTypes.Order, order.Id, 3,
            await BodyAsync(order, box.TenantId, new Dictionary<string, object?> { ["OrderNumber"] = "KAPANIS-SONRASI" })));

        result.Error.ShouldBeNull();
        result.Accepted.ShouldBeTrue();
        var stored = (await CloudAsync<OrderEntity>(box.TenantId, order.Id))!;
        stored.OrderNumber.ShouldBe("KAPANIS-SONRASI");
        stored.OwnerOrganizationUnitId.ShouldBeNull();
    }

    /* Spec 0011 AC-24b */

    [Fact]
    public async Task Should_Apply_Later_Event_From_Own_Branch_When_Cloud_Released_Cancelled_Order()
    {
        var box = await ArrangeBoxAsync();
        var order = NewOrder(box);
        await SubmitAcceptedAsync(box, order, 1);
        order.Cancel(null, null, DateTime.UtcNow);
        await SubmitAcceptedAsync(box, order, 2);
        (await CloudAsync<OrderEntity>(box.TenantId, order.Id))!.OwnerOrganizationUnitId.ShouldBeNull();

        var result = await Ingest.SubmitAsync(Event(box, SyncEventTypes.Order, order.Id, 3,
            await BodyAsync(order, box.TenantId, new Dictionary<string, object?> { ["OrderNumber"] = "IPTAL-SONRASI" })));

        result.Accepted.ShouldBeTrue();
        (await CloudAsync<OrderEntity>(box.TenantId, order.Id))!.OrderNumber.ShouldBe("IPTAL-SONRASI");
    }

    /* Spec 0011 AC-25 */

    [Fact]
    public async Task Should_Not_Apply_Event_From_Another_Branch_When_Order_Is_Closed()
    {
        var box = await ArrangeBoxAsync();
        var other = await ArrangeBoxAsync(box.TenantId);
        var order = NewOrder(box);
        await SubmitAcceptedAsync(box, order, 1);
        order.DeliverLinesDirectly(order.Lines.ToList(), DateTime.UtcNow);
        order.AddPayment(Restaurant.Order.PaymentType.Card, 10m, 0m, DateTime.UtcNow, box.UserId);
        order.Close(DateTime.UtcNow);
        await SubmitAcceptedAsync(box, order, 2);

        var result = await Ingest.SubmitAsync(Event(other, SyncEventTypes.Order, order.Id, 1,
            await BodyAsync(order, box.TenantId, new Dictionary<string, object?>
            {
                ["OrderNumber"] = "BASKA-SUBE",
                ["OrganizationUnitId"] = other.BranchId
            })));

        result.Accepted.ShouldBeFalse();
        result.Error.ShouldBe(SyncErrorCodes.EventOwnershipMismatch);
        (await CloudAsync<OrderEntity>(box.TenantId, order.Id))!.OrderNumber.ShouldBe(order.OrderNumber);
    }

    /* ========================================
     * YARDIMCILAR
     * ======================================== */

    private async Task SubmitAcceptedAsync(Box box, OrderEntity order, long seq)
    {
        var result = await Ingest.SubmitAsync(Event(box, SyncEventTypes.Order, order.Id, seq, await BodyAsync(order, box.TenantId)));
        result.Error.ShouldBeNull();
        result.Accepted.ShouldBeTrue();
    }

    private static OrderEntity NewOrder(Box box)
    {
        var order = new OrderEntity(Guid.NewGuid(), box.BranchId, $"OLAY-{Guid.NewGuid():N}"[..20]) { TenantId = box.TenantId };
        order.AcquireOwnership(box.BranchId, DateTime.UtcNow, 0);
        order.AddLine(Guid.NewGuid(), quantity: 1, unitPrice: 10m, taxRate: 0);
        return order;
    }

    private async Task<Guid> InsertIngredientAsync(Box box)
    {
        using var tenant = GetRequiredService<ICurrentTenant>().Change(box.TenantId);
        var definition = new Restaurant.Inventory.Entities.IngredientDefinition(Guid.NewGuid(), "Olay unu",
            $"OLAY-{Guid.NewGuid():N}"[..16], Restaurant.Inventory.Entities.UnitOfMeasure.Kilogram);
        var ingredient = new Restaurant.Inventory.Entities.Ingredient(Guid.NewGuid(), definition.Id, unitCost: 3m)
        {
            OrganizationUnitId = box.BranchId
        };
        await WithUnfilteredUow(async () =>
        {
            await GetRequiredService<Volo.Abp.Domain.Repositories.IRepository<Restaurant.Inventory.Entities.IngredientDefinition, Guid>>()
                .InsertAsync(definition, autoSave: true);
            await GetRequiredService<Volo.Abp.Domain.Repositories.IRepository<Restaurant.Inventory.Entities.Ingredient, Guid>>()
                .InsertAsync(ingredient, autoSave: true);
        });
        return ingredient.Id;
    }

    private async Task<Guid> SubmitCashSessionAsync(Box box)
    {
        var session = new Restaurant.Shared.Entities.CashSession(Guid.NewGuid(), box.BranchId, box.UserId, 100m, DateTime.UtcNow, box.UserId);
        session.AcquireOwnership(box.BranchId, DateTime.UtcNow, 0);
        (await Ingest.SubmitAsync(Event(box, SyncEventTypes.CashSession, session.Id, 1,
            await BodyAsync(session, box.TenantId)))).Accepted.ShouldBeTrue();
        return session.Id;
    }

    private async Task<Restaurant.Sync.Dtos.SubmitSyncEventDto> OrderEventAsync(Box box)
    {
        var order = NewOrder(box);
        return Event(box, SyncEventTypes.Order, order.Id, 1, await BodyAsync(order, box.TenantId));
    }

    private static Guid AggregateId(Restaurant.Sync.Dtos.SubmitSyncEventDto input) =>
        Guid.Parse(input.StreamId![(input.StreamId.IndexOf('/') + 1)..]);

    private async Task ShouldBeBoxRejectedAsync(Restaurant.Sync.Dtos.SubmitSyncEventDto input)
    {
        var result = await Ingest.SubmitAsync(input);

        result.IsPermanentFailure.ShouldBeTrue();
        result.Error.ShouldBe(SyncErrorCodes.EventBoxRejected);
    }

    private Restaurant.Inventory.Entities.StockTransfer StockTransfer(Guid transferId, Box source, Box destination)
    {
        using (GetRequiredService<ICurrentTenant>().Change(source.TenantId))
        {
            return new Restaurant.Inventory.Entities.StockTransfer(
                transferId, source.BranchId, destination.BranchId, $"TR-{transferId:N}"[..12]);
        }
    }

    private async Task<int> InboxCountAsync(Guid tenantId, Guid aggregateId)
    {
        var count = 0;
        using (GetRequiredService<ICurrentTenant>().Change(tenantId))
        {
            await WithUnfilteredUow(async () =>
            {
                var query = await GetRequiredService<Volo.Abp.Domain.Repositories.IRepository<SyncEventInbox, Guid>>().GetQueryableAsync();
                count = query.Count(x => x.StreamId.EndsWith(aggregateId.ToString()));
            });
        }

        return count;
    }
}
