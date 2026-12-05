using System.Linq;
using System.Text.Json;
using Microsoft.Extensions.Logging;
using Restaurant.Sync.Bootstrap;
using Restaurant.Sync.Events;
using Shouldly;
using Xunit;
using static Restaurant.Sync.Tests.Events.SyncEventTestKit;

namespace Restaurant.Sync.Tests.Events;

/// <summary>Sürüm yükselticileri ve destek penceresi; bugünkü sürüm testte v3'tür.</summary>
public class SyncEventUpcasterChain_Tests
{
    /// <summary>Alanın adını değiştiren yükseltici.</summary>
    private sealed class RenameFieldUpcaster(int fromVersion, string oldName, string newName) : ISyncEventUpcaster
    {
        public string EventType => SyncEventTestKit.EventType;

        public int FromVersion => fromVersion;

        public BootstrapRow Upcast(BootstrapRow body)
        {
            body.Values[newName] = body.Values[oldName];
            body.Values.Remove(oldName);

            return body;
        }
    }

    private sealed class NoopUpcaster(int fromVersion) : ISyncEventUpcaster
    {
        public string EventType => SyncEventTestKit.EventType;

        public int FromVersion => fromVersion;

        public BootstrapRow Upcast(BootstrapRow body) => body;
    }

    // v1: Number, Total · v2: Code, Total · v3: Code, Price
    private static SyncEventOptions V3Options(bool withV2Upcaster = true)
    {
        var options = Options(currentVersion: 3);
        options.AddUpcaster(new RenameFieldUpcaster(1, "Number", "Code"));

        if (withV2Upcaster)
        {
            options.AddUpcaster(new RenameFieldUpcaster(2, "Total", "Price"));
        }

        return options;
    }

    private static BootstrapRow V1Body()
    {
        var body = FullBody();
        body.Values["Number"] = body.Values["Code"];
        body.Values.Remove("Code");
        body.Values["Total"] = body.Values["Price"];
        body.Values.Remove("Price");

        return body;
    }

    private static BootstrapRow V2Body()
    {
        var body = FullBody();
        body.Values["Total"] = body.Values["Price"];
        body.Values.Remove("Price");

        return body;
    }

    private static SyncEventReadDecision Read(SyncEventOptions options, SyncEvent @event)
        => Reader(options).Read(@event, Model());

    /* AC-18 */

    [Fact]
    public void A_v1_body_should_pass_both_upcasters_and_be_read_as_v3()
    {
        var decision = Read(V3Options(), Event(V1Body(), version: 1));

        decision.Outcome.ShouldBe(SyncEventReadOutcome.Applicable);
        decision.Body!.Values.ContainsKey("Number").ShouldBeFalse();
        decision.Body.Values.ContainsKey("Total").ShouldBeFalse();
        decision.Body.Values["Code"].GetString().ShouldBe("C-1");
        decision.Body.Values["Price"].GetDecimal().ShouldBe(12.25m);
    }

    /* AC-19 */

    [Fact]
    public void A_v2_body_should_pass_only_the_v2_upcaster()
    {
        var calls = new System.Collections.Generic.List<int>();
        var options = Options(currentVersion: 3);
        options.AddUpcaster(new Recording(1, calls));
        options.AddUpcaster(new Recording(2, calls, "Total", "Price"));

        var decision = Read(options, Event(V2Body(), version: 2));

        decision.Outcome.ShouldBe(SyncEventReadOutcome.Applicable);
        calls.ShouldBe(new[] { 2 });
        decision.Body!.Values["Price"].GetDecimal().ShouldBe(12.25m);
    }

    private sealed class Recording(int fromVersion, System.Collections.Generic.List<int> calls,
        string? oldName = null, string? newName = null) : ISyncEventUpcaster
    {
        public string EventType => SyncEventTestKit.EventType;

        public int FromVersion => fromVersion;

        public BootstrapRow Upcast(BootstrapRow body)
        {
            calls.Add(fromVersion);

            if (oldName != null && newName != null)
            {
                body.Values[newName] = body.Values[oldName];
                body.Values.Remove(oldName);
            }

            return body;
        }
    }

    [Fact]
    public void A_body_at_the_current_version_should_pass_no_upcaster()
    {
        var calls = new System.Collections.Generic.List<int>();
        var options = Options(currentVersion: 3);
        options.AddUpcaster(new Recording(1, calls));
        options.AddUpcaster(new Recording(2, calls));

        Read(options, Event(FullBody(), version: 3)).Outcome.ShouldBe(SyncEventReadOutcome.Applicable);

        calls.ShouldBeEmpty();
    }

    /* AC-20 */

    [Fact]
    public void A_renamed_field_should_be_read_under_its_new_name_with_its_old_value()
    {
        var body = V1Body();
        body.Values["Number"] = Json("N-100");

        var decision = Read(V3Options(), Event(body, version: 1));

        decision.Outcome.ShouldBe(SyncEventReadOutcome.Applicable);
        decision.Body!.Values["Code"].GetString().ShouldBe("N-100");
        decision.MissingFields.ShouldBeEmpty();
    }

    [Fact]
    public void Upgrading_should_not_change_the_body_of_the_event_it_was_given()
    {
        var @event = Event(V1Body(), version: 1);

        Read(V3Options(), @event).Outcome.ShouldBe(SyncEventReadOutcome.Applicable);

        @event.Body.Values.ContainsKey("Number").ShouldBeTrue();
        @event.Body.Values.ContainsKey("Code").ShouldBeFalse();
    }

    /* AC-21 */

    [Fact]
    public void A_body_older_than_the_three_version_window_should_be_a_transient_reject()
    {
        var options = Options(currentVersion: 4);
        options.AddUpcaster(new NoopUpcaster(2));
        options.AddUpcaster(new NoopUpcaster(3));

        var decision = Read(options, Event(FullBody(), version: 1));

        decision.Outcome.ShouldBe(SyncEventReadOutcome.TransientReject);
        decision.ReasonCode.ShouldBe(SyncErrorCodes.EventSchemaVersionTooOld);

        // Pencerenin alt sınırı okunur: v2, v3 ve v4.
        Read(options, Event(FullBody(), version: 2)).Outcome.ShouldBe(SyncEventReadOutcome.Applicable);
        Read(options, Event(FullBody(), version: 4)).Outcome.ShouldBe(SyncEventReadOutcome.Applicable);
    }

    [Fact]
    public void The_window_should_not_move_while_the_schema_version_stays_the_same()
    {
        // Biçimi değiştirmeyen kutu sürümleri şema sürümünü artırmaz; v1 hâlâ okunabilir.
        Read(Options(currentVersion: 3).WithNoopUpcasters(1, 2), Event(FullBody(), version: 1))
            .Outcome.ShouldBe(SyncEventReadOutcome.Applicable);
    }

    /* AC-22a */

    [Fact]
    public void A_missing_upcaster_should_be_reported_with_the_event_type_and_the_version()
    {
        var chain = Chain(Microsoft.Extensions.Options.Options.Create(V3Options(withV2Upcaster: false)));

        chain.Gaps.Count.ShouldBe(1);
        chain.Gaps[0].EventType.ShouldBe(EventType);
        chain.Gaps[0].FromVersion.ShouldBe(2);
        chain.Gaps[0].ToString().ShouldContain("'TestRoot'");
        chain.Gaps[0].ToString().ShouldContain("v2");
    }

    [Fact]
    public void A_complete_chain_should_report_no_gap()
    {
        Chain(Microsoft.Extensions.Options.Options.Create(V3Options())).Gaps.ShouldBeEmpty();
    }

    /* AC-22b */

    [Fact]
    public void Building_a_chain_with_a_missing_upcaster_should_not_throw_and_should_log_the_gap()
    {
        var logs = new CapturedLogs();
        using var factory = LoggerFactory.Create(builder => builder.AddProvider(new CapturingLoggerProvider(logs)));

        var chain = Chain(
            Microsoft.Extensions.Options.Options.Create(V3Options(withV2Upcaster: false)),
            factory.CreateLogger<SyncEventUpcasterChain>());

        chain.Gaps.Count.ShouldBe(1);

        var error = logs.Entries.Single(x => x.Level == LogLevel.Error);
        error.Message.ShouldContain("TestRoot");
        error.Message.ShouldContain("v2");
    }

    /* AC-22c */

    [Fact]
    public void An_event_that_must_pass_the_missing_upcaster_should_be_a_transient_reject()
    {
        var options = V3Options(withV2Upcaster: false);

        foreach (var version in new[] { 1, 2 })
        {
            var decision = Read(options, Event(version == 1 ? V1Body() : V2Body(), version: version));

            decision.Outcome.ShouldBe(SyncEventReadOutcome.TransientReject);
            decision.ReasonCode.ShouldBe(SyncErrorCodes.EventUpcasterMissing);
        }
    }

    /* AC-22d */

    [Fact]
    public void An_event_that_does_not_pass_the_missing_upcaster_should_be_applicable()
    {
        var options = V3Options(withV2Upcaster: false);

        Read(options, Event(FullBody(), version: 3)).Outcome.ShouldBe(SyncEventReadOutcome.Applicable);
    }

    [Fact]
    public void Upgrading_should_fail_only_for_versions_whose_path_crosses_the_missing_link()
    {
        var options = V3Options(withV2Upcaster: false);
        var chain = Chain(Microsoft.Extensions.Options.Options.Create(options));
        var registration = options.EventTypes[EventType];

        chain.TryUpgrade(registration, 3, FullBody(), out _).ShouldBeTrue();
        chain.TryUpgrade(registration, 2, FullBody(), out _).ShouldBeFalse();
    }

    /* Kayıt hatası: aynı yükseltici iki kez */

    [Fact]
    public void A_duplicate_upcaster_should_be_logged_and_the_first_one_used()
    {
        var logs = new CapturedLogs();
        using var factory = LoggerFactory.Create(builder => builder.AddProvider(new CapturingLoggerProvider(logs)));
        var options = V3Options();
        options.AddUpcaster(new NoopUpcaster(1));

        var chain = Chain(Microsoft.Extensions.Options.Options.Create(options), factory.CreateLogger<SyncEventUpcasterChain>());

        chain.Gaps.ShouldBeEmpty();
        logs.Entries.Count(x => x.Level == LogLevel.Warning).ShouldBe(1);
        Read(options, Event(V1Body(), version: 1)).Body!.Values["Code"].ValueKind.ShouldBe(JsonValueKind.String);
    }
}

internal static class SyncEventOptionsTestExtensions
{
    public static SyncEventOptions WithNoopUpcasters(this SyncEventOptions options, params int[] fromVersions)
    {
        foreach (var version in fromVersions)
        {
            options.AddUpcaster(new NoopUpcasterFor(version));
        }

        return options;
    }

    private sealed class NoopUpcasterFor(int fromVersion) : ISyncEventUpcaster
    {
        public string EventType => SyncEventTestKit.EventType;

        public int FromVersion => fromVersion;

        public BootstrapRow Upcast(BootstrapRow body) => body;
    }
}
