using System.Text.Json;
using Restaurant.Sync.Bootstrap;
using Restaurant.Sync.Events;
using Shouldly;
using Xunit;
using static Restaurant.Sync.Tests.Events.SyncEventTestKit;

namespace Restaurant.Sync.Tests.Events;

/// <summary>Bulutun olay gövdesini bugünkü modele göre okuma kararı (eksik alan kuralı).</summary>
public class SyncEventReader_Tests
{
    private static SyncEventReadDecision Read(SyncEvent @event) => Reader().Read(@event, Model());

    private static T ValueOf<T>(BootstrapRow row, string name) => row.Values[name].Deserialize<T>(BootstrapJson.Options)!;

    /* AC-9 */

    [Fact]
    public void A_complete_body_should_be_applicable_without_any_defaulted_field()
    {
        var decision = Read(Event(FullBody()));

        decision.Outcome.ShouldBe(SyncEventReadOutcome.Applicable);
        decision.ReasonCode.ShouldBeNull();
        decision.DefaultedFields.ShouldBeEmpty();
        decision.NulledFields.ShouldBeEmpty();
        decision.MissingFields.ShouldBeEmpty();
        ValueOf<decimal>(decision.Body!, "Price").ShouldBe(12.25m);
    }

    /* AC-10 */

    [Fact]
    public void A_missing_marked_field_should_take_the_marker_value_and_be_named_in_the_decision()
    {
        var body = FullBody();
        body.Values.Remove("Price");
        body.Values.Remove("Status");

        var decision = Read(Event(body));

        decision.Outcome.ShouldBe(SyncEventReadOutcome.Applicable);
        decision.DefaultedFields.ShouldBe(new[] { "Price", "Status" }, ignoreOrder: true);
        ValueOf<decimal>(decision.Body!, "Price").ShouldBe(7.5m);
        ValueOf<SyncEventTestStatus>(decision.Body!, "Status").ShouldBe(SyncEventTestStatus.Closed);
    }

    [Fact]
    public void A_missing_marked_field_of_an_owned_child_should_take_the_marker_value()
    {
        var body = FullBody();
        body.Owned["Items"][1].Values.Remove("Quantity");

        var decision = Read(Event(body));

        decision.Outcome.ShouldBe(SyncEventReadOutcome.Applicable);
        decision.DefaultedFields.ShouldBe(new[] { "Items[1].Quantity" });
        ValueOf<decimal>(decision.Body!.Owned["Items"][1], "Quantity").ShouldBe(1m);
        ValueOf<decimal>(decision.Body.Owned["Items"][0], "Quantity").ShouldBe(3m);
    }

    /* AC-11 */

    [Fact]
    public void A_missing_unmarked_nullable_field_should_become_null_and_be_named_in_the_decision()
    {
        var body = FullBody();
        body.Values.Remove("Note");
        body.Owned["Items"][0].Values.Remove("Remark");

        var decision = Read(Event(body));

        decision.Outcome.ShouldBe(SyncEventReadOutcome.Applicable);
        decision.NulledFields.ShouldBe(new[] { "Note", "Items[0].Remark" }, ignoreOrder: true);
        decision.Body!.Values["Note"].ValueKind.ShouldBe(JsonValueKind.Null);
        decision.Body.Owned["Items"][0].Values["Remark"].ValueKind.ShouldBe(JsonValueKind.Null);
        decision.DefaultedFields.ShouldBeEmpty();
    }

    /* AC-12 */

    [Fact]
    public void A_missing_unmarked_required_field_should_hold_the_event_and_name_the_field()
    {
        var body = FullBody();
        body.Values.Remove("Code");

        var decision = Read(Event(body));

        decision.Outcome.ShouldBe(SyncEventReadOutcome.Hold);
        decision.ReasonCode.ShouldBe(SyncErrorCodes.EventFieldMissing);
        decision.MissingFields.ShouldBe(new[] { "Code" });
        decision.Body.ShouldBeNull();
    }

    /* AC-13 */

    [Fact]
    public void A_marked_field_that_is_present_as_null_should_stay_null()
    {
        var body = FullBody();
        body.Values["Discount"] = Json(null);

        var decision = Read(Event(body));

        decision.Outcome.ShouldBe(SyncEventReadOutcome.Applicable);
        decision.Body!.Values["Discount"].ValueKind.ShouldBe(JsonValueKind.Null);
        decision.DefaultedFields.ShouldBeEmpty();
        decision.NulledFields.ShouldBeEmpty();
    }

    [Fact]
    public void A_missing_marked_nullable_field_should_take_the_marker_value_not_null()
    {
        var body = FullBody();
        body.Values.Remove("Discount");

        var decision = Read(Event(body));

        ValueOf<decimal?>(decision.Body!, "Discount").ShouldBe(5m);
        decision.DefaultedFields.ShouldBe(new[] { "Discount" });
    }

    /* AC-14 */

    [Fact]
    public void A_missing_required_field_of_an_owned_child_should_hold_the_event()
    {
        var body = FullBody();
        body.Owned["Items"][1].Values.Remove("Label");

        var decision = Read(Event(body));

        decision.Outcome.ShouldBe(SyncEventReadOutcome.Hold);
        decision.MissingFields.ShouldBe(new[] { "Items[1].Label" });
    }

    [Fact]
    public void A_missing_owned_collection_should_hold_the_event_instead_of_reading_it_as_empty()
    {
        var body = FullBody();
        body.Owned.Remove("Items");

        var decision = Read(Event(body));

        decision.Outcome.ShouldBe(SyncEventReadOutcome.Hold);
        decision.MissingFields.ShouldBe(new[] { "Items" });
    }

    [Fact]
    public void An_empty_owned_collection_should_be_applicable()
    {
        var body = FullBody();
        body.Owned["Items"] = [];

        Read(Event(body)).Outcome.ShouldBe(SyncEventReadOutcome.Applicable);
    }

    [Fact]
    public void All_missing_fields_should_be_reported_together()
    {
        var body = FullBody();
        body.Values.Remove("Code");
        body.Owned["Items"][0].Values.Remove("Label");
        body.Owned["Items"][1].Values.Remove("Label");

        Read(Event(body)).MissingFields.ShouldBe(new[] { "Code", "Items[0].Label", "Items[1].Label" }, ignoreOrder: true);
    }

    /* AC-15 */

    [Fact]
    public void A_field_that_is_not_in_the_model_should_not_affect_the_decision()
    {
        var body = FullBody();
        body.Values["RemovedInThisVersion"] = Json("x");
        body.Owned["Items"][0].Values["AlsoUnknown"] = Json(1);
        body.Owned["Unknown"] = [new BootstrapRow()];

        var decision = Read(Event(body));

        decision.Outcome.ShouldBe(SyncEventReadOutcome.Applicable);
        decision.DefaultedFields.ShouldBeEmpty();
        decision.NulledFields.ShouldBeEmpty();
        decision.MissingFields.ShouldBeEmpty();
    }

    /* AC-16 */

    [Fact]
    public void An_unknown_event_type_should_be_a_transient_reject()
    {
        var decision = Read(Event(FullBody(), eventType: "FutureThing"));

        decision.Outcome.ShouldBe(SyncEventReadOutcome.TransientReject);
        decision.ReasonCode.ShouldBe(SyncErrorCodes.EventTypeUnknown);
    }

    /* AC-17 */

    [Fact]
    public void A_schema_version_newer_than_the_cloud_knows_should_be_a_transient_reject()
    {
        var decision = Read(Event(FullBody(), version: 2));

        decision.Outcome.ShouldBe(SyncEventReadOutcome.TransientReject);
        decision.ReasonCode.ShouldBe(SyncErrorCodes.EventSchemaVersionTooNew);
    }

    /* Okuma, çağıranın olayını değiştirmez */

    [Fact]
    public void Reading_should_not_change_the_body_of_the_event_it_was_given()
    {
        var body = FullBody();
        body.Values.Remove("Price");
        body.Owned["Items"][0].Values.Remove("Remark");
        var @event = Event(body);

        Read(@event).Outcome.ShouldBe(SyncEventReadOutcome.Applicable);

        @event.Body.Values.ContainsKey("Price").ShouldBeFalse();
        @event.Body.Owned["Items"][0].Values.ContainsKey("Remark").ShouldBeFalse();
    }

    /* AC-3: işaretin tek tanım yeri model; okuyucu değeri modelden alır */

    [Fact]
    public void The_default_should_follow_the_model_definition()
    {
        var body = FullBody();
        body.Values.Remove("Price");

        using var context = SyncEventTestDbContext.Create(SyncEventTestVariant.Unmarked);

        // İşaretsiz modelde aynı alan boş olamayan ve varsayılansız olduğu için olay bekletilir.
        var decision = Reader().Read(Event(body), context.Model);

        decision.Outcome.ShouldBe(SyncEventReadOutcome.Hold);
        decision.MissingFields.ShouldBe(new[] { "Price" });
        decision.Body.ShouldBeNull();
        Read(Event(body)).Outcome.ShouldBe(SyncEventReadOutcome.Applicable);
    }

    [Fact]
    public void The_registration_lookup_should_return_null_for_an_unknown_type()
    {
        Reader().FindRegistration("Nope").ShouldBeNull();
        Reader().FindRegistration(null).ShouldBeNull();
        Reader().FindRegistration(EventType)!.ClrType.ShouldBe(typeof(SyncEventTestRoot));
    }
}
