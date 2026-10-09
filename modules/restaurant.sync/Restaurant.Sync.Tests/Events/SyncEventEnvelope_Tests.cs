using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;
using Restaurant.Sync.Bootstrap;
using Restaurant.Sync.Events;
using Shouldly;
using Xunit;

namespace Restaurant.Sync.Tests.Events;

/// <summary>Zarfın alanları, boş tanımı ve gövde özetinin kuralları.</summary>
public class SyncEventEnvelope_Tests
{
    public static SyncEventEnvelope NewEnvelope() => new()
    {
        EventId = Guid.NewGuid(),
        StreamId = "Order/" + Guid.NewGuid(),
        StreamSeq = 12,
        EventType = "Order",
        SchemaVersion = 3,
        OccurredAt = new DateTime(2026, 10, 9, 12, 30, 45, DateTimeKind.Utc).AddTicks(1234),
        BoxId = Guid.NewGuid(),
        TenantId = Guid.NewGuid(),
        OrganizationUnitId = Guid.NewGuid(),
        ActorUserId = Guid.NewGuid(),
        TerminalId = Guid.NewGuid(),
        CausationId = Guid.NewGuid(),
        PayloadHash = "ab12"
    };

    public static JsonElement Json(object? value)
        => JsonSerializer.SerializeToElement(value, BootstrapJson.Options);

    private static BootstrapRow Row(params (string Name, object? Value)[] values)
    {
        var row = new BootstrapRow();

        foreach (var (name, value) in values)
        {
            row.Values[name] = Json(value);
        }

        return row;
    }

    /* AC-4 */

    [Fact]
    public void Every_envelope_field_should_survive_a_serialization_round_trip()
    {
        var envelope = NewEnvelope();

        var back = JsonSerializer.Deserialize<SyncEventEnvelope>(
            JsonSerializer.Serialize(envelope, BootstrapJson.Options), BootstrapJson.Options)!;

        back.ShouldBeEquivalentTo(envelope);
        back.OccurredAt!.Value.Ticks.ShouldBe(envelope.OccurredAt!.Value.Ticks);
    }

    [Fact]
    public void Empty_optional_fields_should_stay_empty_after_a_round_trip_and_not_count_as_empty()
    {
        var envelope = NewEnvelope();
        envelope.ActorUserId = null;
        envelope.TerminalId = null;
        envelope.CausationId = null;

        var back = JsonSerializer.Deserialize<SyncEventEnvelope>(
            JsonSerializer.Serialize(envelope, BootstrapJson.Options), BootstrapJson.Options)!;

        back.ActorUserId.ShouldBeNull();
        back.TerminalId.ShouldBeNull();
        back.CausationId.ShouldBeNull();
        back.FindEmptyFields().ShouldBeEmpty();
    }

    /* AC-5a … AC-5j: boş olamayan her alan için bir durum */

    public static TheoryData<string> RequiredFields => new()
    {
        nameof(SyncEventEnvelope.EventId),
        nameof(SyncEventEnvelope.StreamId),
        nameof(SyncEventEnvelope.TenantId),
        nameof(SyncEventEnvelope.StreamSeq),
        nameof(SyncEventEnvelope.EventType),
        nameof(SyncEventEnvelope.SchemaVersion),
        nameof(SyncEventEnvelope.OccurredAt),
        nameof(SyncEventEnvelope.BoxId),
        nameof(SyncEventEnvelope.OrganizationUnitId),
        nameof(SyncEventEnvelope.PayloadHash)
    };

    /// <summary>Alanın "boş" tanımına giren her biçimi (telde eksik gelen ve sıfırlanan) üretir.</summary>
    public static IEnumerable<Action<SyncEventEnvelope>> Blanken(string field) => field switch
    {
        nameof(SyncEventEnvelope.EventId) => [e => e.EventId = null, e => e.EventId = Guid.Empty],
        nameof(SyncEventEnvelope.StreamId) => [e => e.StreamId = null, e => e.StreamId = "  "],
        nameof(SyncEventEnvelope.TenantId) => [e => e.TenantId = null, e => e.TenantId = Guid.Empty],
        nameof(SyncEventEnvelope.StreamSeq) => [e => e.StreamSeq = null, e => e.StreamSeq = 0, e => e.StreamSeq = -1],
        nameof(SyncEventEnvelope.EventType) => [e => e.EventType = null, e => e.EventType = ""],
        nameof(SyncEventEnvelope.SchemaVersion) => [e => e.SchemaVersion = null, e => e.SchemaVersion = 0],
        nameof(SyncEventEnvelope.OccurredAt) => [e => e.OccurredAt = null, e => e.OccurredAt = default(DateTime)],
        nameof(SyncEventEnvelope.BoxId) => [e => e.BoxId = null, e => e.BoxId = Guid.Empty],
        nameof(SyncEventEnvelope.OrganizationUnitId) => [e => e.OrganizationUnitId = null, e => e.OrganizationUnitId = Guid.Empty],
        nameof(SyncEventEnvelope.PayloadHash) => [e => e.PayloadHash = null, e => e.PayloadHash = " "],
        _ => throw new ArgumentOutOfRangeException(nameof(field), field, null)
    };

    [Theory]
    [MemberData(nameof(RequiredFields))]
    public void An_event_with_an_empty_required_envelope_field_should_be_a_permanent_reject(string field)
    {
        foreach (var blank in Blanken(field))
        {
            var decision = SyncEventTestKit.Reader().Read(
                SyncEventTestKit.Event(SyncEventTestKit.FullBody(), tweak: blank), SyncEventTestKit.Model());

            decision.Outcome.ShouldBe(SyncEventReadOutcome.PermanentReject);
            decision.ReasonCode.ShouldBe(SyncErrorCodes.EventEnvelopeInvalid);
            decision.InvalidEnvelopeFields.ShouldBe(new[] { field });
        }
    }

    [Fact]
    public void An_event_whose_body_was_changed_after_hashing_should_be_a_permanent_reject()
    {
        var @event = SyncEventTestKit.Event(SyncEventTestKit.FullBody());
        @event.Body.Owned["Items"][1].Values["Quantity"] = Json(4.01m);

        var decision = SyncEventTestKit.Reader().Read(@event, SyncEventTestKit.Model());

        decision.Outcome.ShouldBe(SyncEventReadOutcome.PermanentReject);
        decision.ReasonCode.ShouldBe(SyncErrorCodes.EventPayloadHashMismatch);
    }

    [Fact]
    public void An_event_whose_envelope_is_null_on_the_wire_should_be_a_permanent_reject()
    {
        var @event = SyncEventTestKit.Event(SyncEventTestKit.FullBody());
        @event.Envelope = null!;

        var decision = SyncEventTestKit.Reader().Read(@event, SyncEventTestKit.Model());

        decision.Outcome.ShouldBe(SyncEventReadOutcome.PermanentReject);
        decision.ReasonCode.ShouldBe(SyncErrorCodes.EventEnvelopeInvalid);
        decision.InvalidEnvelopeFields.ShouldBe(new[] { nameof(SyncEvent.Envelope) });
    }

    public static TheoryData<string> NullBodyParts => new() { "Body", "Values", "Owned", "OwnedList", "OwnedChild" };

    [Theory]
    [MemberData(nameof(NullBodyParts))]
    public void An_event_with_a_null_body_part_should_be_a_permanent_reject(string part)
    {
        var @event = SyncEventTestKit.Event(SyncEventTestKit.FullBody());

        switch (part)
        {
            case "Body": @event.Body = null!; break;
            case "Values": @event.Body.Values = null!; break;
            case "Owned": @event.Body.Owned = null!; break;
            case "OwnedList": @event.Body.Owned["Items"] = null!; break;
            case "OwnedChild": @event.Body.Owned["Items"][1] = null!; break;
        }

        var decision = SyncEventTestKit.Reader().Read(@event, SyncEventTestKit.Model());

        decision.Outcome.ShouldBe(SyncEventReadOutcome.PermanentReject);
        decision.ReasonCode.ShouldBe(SyncErrorCodes.EventPayloadHashMismatch);
    }

    [Fact]
    public void An_event_with_reordered_body_fields_should_still_match_its_hash()
    {
        var @event = SyncEventTestKit.Event(SyncEventTestKit.FullBody());
        @event.Body.Values = @event.Body.Values.Reverse().ToDictionary(x => x.Key, x => x.Value);

        SyncEventTestKit.Reader().Read(@event, SyncEventTestKit.Model()).Outcome.ShouldBe(SyncEventReadOutcome.Applicable);
    }

    [Fact]
    public void A_complete_envelope_should_have_no_empty_field()
    {
        NewEnvelope().FindEmptyFields().ShouldBeEmpty();
    }

    [Theory]
    [MemberData(nameof(RequiredFields))]
    public void An_empty_required_field_should_be_reported_by_its_name(string field)
    {
        foreach (var blank in Blanken(field))
        {
            var envelope = NewEnvelope();
            blank(envelope);

            envelope.FindEmptyFields().ShouldBe(new[] { field });
        }
    }

    /* AC-8 */

    [Fact]
    public void The_hash_should_not_depend_on_the_order_of_fields()
    {
        var first = Row(("Price", 2.5m), ("Code", "A"), ("Note", null));
        first.Owned["Items"] = [Row(("Position", 1), ("Label", "x")), Row(("Position", 2), ("Label", "y"))];

        var second = Row(("Note", null), ("Code", "A"), ("Price", 2.5m));
        second.Owned["Items"] = [Row(("Label", "x"), ("Position", 1)), Row(("Label", "y"), ("Position", 2))];

        SyncEventPayloadHasher.Compute(second).ShouldBe(SyncEventPayloadHasher.Compute(first));
    }

    [Fact]
    public void The_hash_should_not_depend_on_the_order_of_keys_inside_a_nested_value()
    {
        var first = new BootstrapRow();
        first.Values["Settings"] = JsonDocument.Parse("""{"a":1,"b":{"x":true,"y":null}}""").RootElement.Clone();

        var second = new BootstrapRow();
        second.Values["Settings"] = JsonDocument.Parse("""{"b":{"y":null,"x":true},"a":1}""").RootElement.Clone();

        SyncEventPayloadHasher.Compute(second).ShouldBe(SyncEventPayloadHasher.Compute(first));
    }

    [Fact]
    public void The_hash_should_depend_on_the_order_of_owned_children()
    {
        var first = new BootstrapRow();
        first.Owned["Items"] = [Row(("Position", 1)), Row(("Position", 2))];

        var second = new BootstrapRow();
        second.Owned["Items"] = [Row(("Position", 2)), Row(("Position", 1))];

        SyncEventPayloadHasher.Compute(second).ShouldNotBe(SyncEventPayloadHasher.Compute(first));
    }

    /* AC-7 (özet düzeyi; ret kararı okuyucu testlerinde) */

    [Fact]
    public void Changing_a_single_value_should_change_the_hash()
    {
        var body = Row(("Price", 2.5m), ("Code", "A"));
        body.Owned["Items"] = [Row(("Position", 1), ("Quantity", 3m))];
        var before = SyncEventPayloadHasher.Compute(body);

        body.Owned["Items"][0].Values["Quantity"] = Json(4m);

        SyncEventPayloadHasher.Compute(body).ShouldNotBe(before);
    }

    [Fact]
    public void A_null_value_and_a_missing_field_should_hash_differently()
    {
        SyncEventPayloadHasher.Compute(Row(("Note", null))).ShouldNotBe(SyncEventPayloadHasher.Compute(new BootstrapRow()));
    }

    [Fact]
    public void The_hash_should_be_a_lowercase_sha256_hex_string()
    {
        var hash = SyncEventPayloadHasher.Compute(Row(("Code", "Türkçe İ")));

        hash.Length.ShouldBe(64);
        hash.ShouldBe(hash.ToLowerInvariant());
    }
}

/// <summary>Kutu tarafı: gerçek bir siparişten üretilen gövdenin özeti, tel üzerinden geçince değişmez.</summary>
public class SyncEventEnvelopeBoxSide_Tests : SyncIntegrationTestBase
{
    /* AC-6 */

    [Fact]
    public async Task The_hash_of_a_real_order_body_should_be_the_same_before_and_after_the_wire()
    {
        var order = new Restaurant.Order.Entities.Order(Guid.NewGuid(), SyncTestData.BranchId, "ORD-0008");
        order.AddLine(Guid.NewGuid(), 2.5m, 19.9m, 0.1m, unitCost: 4.25m);

        BootstrapRow box = null!;

        await WithUnitOfWorkAsync(async () =>
        {
            var dbContext = await BootstrapDbContextResolver.GetDbContextAsync(ServiceProvider, typeof(Restaurant.Order.Entities.Order));
            box = BootstrapRowSerializer.ToRow(dbContext.Entry(order));
        });

        box.Owned["Lines"].Count.ShouldBe(1);

        var boxHash = SyncEventPayloadHasher.Compute(box);

        var sent = JsonSerializer.Serialize(box, BootstrapJson.Options);
        var received = JsonSerializer.Deserialize<BootstrapRow>(sent, BootstrapJson.Options)!;

        SyncEventPayloadHasher.Compute(received).ShouldBe(boxHash);
        SyncEventPayloadHasher.Compute(box).ShouldBe(boxHash);
    }
}
