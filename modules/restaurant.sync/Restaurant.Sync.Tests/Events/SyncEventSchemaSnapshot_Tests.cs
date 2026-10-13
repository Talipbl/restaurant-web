using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Text;
using System.Text.Json;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Restaurant.Shared.Sync;
using Restaurant.Sync.Bootstrap;
using Restaurant.Sync.Events;
using Shouldly;
using Xunit;

namespace Restaurant.Sync.Tests.Events;

/// <summary>
/// Yukarı akan aggregate'lerin EF şeklinin yazılı hâli. Her alan bir satırdır:
/// <c>&lt;olay tipi&gt;/&lt;owned yol&gt;.&lt;alan&gt; | &lt;CLR tipi&gt; | nullable|required | syncDefault=&lt;değer&gt;</c>.
/// Sütun tipi yazılmaz: test host'u SQLite, üretim SQL Server kullanır.
/// </summary>
public static class SyncEventSchema
{
    public static IReadOnlyList<string> Describe(string eventType, IEntityType root)
    {
        var lines = new List<string>();
        DescribeEntity(eventType, root, lines);

        return lines.OrderBy(x => x, StringComparer.Ordinal).ToList();
    }

    private static void DescribeEntity(string path, IEntityType entityType, List<string> lines)
    {
        var ownership = entityType.FindOwnership();

        foreach (var property in entityType.GetProperties())
        {
            if (property.IsShadowProperty() && ownership != null && ownership.Properties.Contains(property))
            {
                continue;
            }

            var marker = property.FindRuntimeAnnotation(SyncDefaultAnnotation.Name);
            var markerText = marker == null
                ? "-"
                : JsonSerializer.Serialize(marker.Value, property.ClrType, BootstrapJson.Options);

            lines.Add($"{path}.{property.Name} | {TypeName(property.ClrType)} | " +
                      $"{(property.IsNullable ? "nullable" : "required")} | syncDefault={markerText}");
        }

        foreach (var navigation in entityType.GetNavigations().Where(n => n.TargetEntityType.IsOwned()))
        {
            var childPath = $"{path}/{navigation.Name}";
            lines.Add($"{childPath} | {(navigation.IsCollection ? "owned-collection" : "owned-reference")}");
            DescribeEntity(childPath, navigation.TargetEntityType, lines);
        }
    }

    private static string TypeName(Type type)
        => Nullable.GetUnderlyingType(type) is { } underlying ? underlying.FullName + "?" : type.FullName!;

    /// <summary>Saklanan ve bugünkü şekil arasındaki farkları alan adıyla söyler; fark yoksa boş döner.</summary>
    public static IReadOnlyList<string> Compare(IEnumerable<string> stored, IEnumerable<string> current)
    {
        var storedByKey = stored.ToDictionary(Key, x => x, StringComparer.Ordinal);
        var currentByKey = current.ToDictionary(Key, x => x, StringComparer.Ordinal);
        var differences = new List<string>();

        foreach (var key in currentByKey.Keys.Except(storedByKey.Keys).Order(StringComparer.Ordinal))
        {
            differences.Add($"EKLENDİ  {key}: {currentByKey[key]}");
        }

        foreach (var key in storedByKey.Keys.Except(currentByKey.Keys).Order(StringComparer.Ordinal))
        {
            differences.Add($"SİLİNDİ  {key}: {storedByKey[key]}");
        }

        foreach (var key in storedByKey.Keys.Intersect(currentByKey.Keys).Order(StringComparer.Ordinal))
        {
            if (storedByKey[key] != currentByKey[key])
            {
                differences.Add($"DEĞİŞTİ  {key}: {storedByKey[key]}  →  {currentByKey[key]}");
            }
        }

        return differences;
    }

    private static string Key(string line)
    {
        var separator = line.IndexOf(" | ", StringComparison.Ordinal);

        return separator < 0 ? line : line[..separator];
    }

    public static string SourceDirectory([CallerFilePath] string path = "") => Path.GetDirectoryName(path)!;
}

public class SyncEventSchemaSnapshot_Tests : SyncIntegrationTestBase
{
    private const string SnapshotFile = "SyncEventSchema.snapshot.txt";
    private const string ReceivedFile = "SyncEventSchema.received.txt";

    private async Task<IReadOnlyList<string>> DescribeRegisteredTypesAsync()
    {
        var registrations = GetRequiredService<IOptions<SyncEventOptions>>().Value.EventTypes.Values
            .OrderBy(x => x.EventType, StringComparer.Ordinal);

        var lines = new List<string>();

        foreach (var registration in registrations)
        {
            await WithUnitOfWorkAsync(async () =>
            {
                var dbContext = await BootstrapDbContextResolver.GetDbContextAsync(ServiceProvider, registration.ClrType);
                var entityType = dbContext.Model.FindEntityType(registration.ClrType)!;

                lines.AddRange(SyncEventSchema.Describe(registration.EventType, entityType));
            });
        }

        return lines;
    }

    /* AC-23 */

    [Fact]
    public async Task The_registered_event_types_should_be_the_upstream_list_and_each_should_resolve_to_a_root_entity()
    {
        var registered = GetRequiredService<IOptions<SyncEventOptions>>().Value.EventTypes;

        registered.Keys.OrderBy(x => x, StringComparer.Ordinal).ShouldBe(
            new[]
            {
                "BusinessDay", "CashMovement", "CashSession", "GoodsReceipt", "Order", "Payment", "ProductionOrder",
                "PurchaseOrder", "StockCount", "StockTransaction", "StockTransfer", "SupplierReturn"
            });

        registered.Keys.OrderBy(x => x, StringComparer.Ordinal)
            .ShouldBe(SyncEventTypes.Aggregates.Keys.OrderBy(x => x, StringComparer.Ordinal));

        foreach (var registration in registered.Values)
        {
            await WithUnitOfWorkAsync(async () =>
            {
                var dbContext = await BootstrapDbContextResolver.GetDbContextAsync(ServiceProvider, registration.ClrType);
                var entityType = dbContext.Model.FindEntityType(registration.ClrType);

                entityType.ShouldNotBeNull(registration.EventType);

                // Kök EF entity'si: başka bir tipin owned çocuğu değil, kendi tablosu ve anahtarı var.
                entityType.IsOwned().ShouldBeFalse(registration.EventType);
                entityType.FindPrimaryKey().ShouldNotBeNull(registration.EventType);
                registration.CurrentVersion.ShouldBe(1, registration.EventType);
            });
        }
    }

    [Fact]
    public void The_registered_chain_should_have_no_missing_link()
    {
        var chain = GetRequiredService<SyncEventUpcasterChain>();

        chain.Gaps.ShouldBeEmpty(string.Join(Environment.NewLine, chain.Gaps.Select(x => x.ToString())));
    }

    /* AC-24 */

    [Fact]
    public async Task The_stored_schema_should_match_the_current_model()
    {
        var current = await DescribeRegisteredTypesAsync();
        var stored = File.ReadAllLines(Path.Combine(AppContext.BaseDirectory, "Events", SnapshotFile))
            .Where(x => !string.IsNullOrWhiteSpace(x) && !x.StartsWith('#'))
            .ToList();

        var differences = SyncEventSchema.Compare(stored, current);

        if (differences.Count > 0)
        {
            var received = Path.Combine(SyncEventSchema.SourceDirectory(), ReceivedFile);
            File.WriteAllText(received, string.Join('\n', current) + "\n", new UTF8Encoding(false));
        }

        differences.ShouldBeEmpty(
            "Yukarı akan bir aggregate'in şekli değişti. Alan adı ya da tipi değiştiyse yükseltici ve yeni " +
            $"altın örnek gerekir (SYNC-EVENTS.md). Gerçek model {ReceivedFile} dosyasına yazıldı; " +
            $"inceleyip {SnapshotFile} olarak değiştirin:{Environment.NewLine}" +
            string.Join(Environment.NewLine, differences));
    }

    /* AC-25 */

    [Fact]
    public void A_new_field_on_an_upstream_aggregate_should_break_the_schema_test_and_name_the_field()
    {
        var baseline = Describe(SyncEventTestVariant.Marked);
        var changed = Describe(SyncEventTestVariant.ExtraField);

        var differences = SyncEventSchema.Compare(baseline, changed);

        differences.Count.ShouldBe(1);
        differences[0].ShouldStartWith("EKLENDİ");
        differences[0].ShouldContain("TestRoot.Extra");
    }

    /* AC-26 */

    [Fact]
    public void A_type_change_on_an_owned_child_field_should_break_the_schema_test_and_name_the_field()
    {
        var baseline = Describe(SyncEventTestVariant.Marked);
        var changed = Describe(SyncEventTestVariant.ItemWeightAsInt);

        var differences = SyncEventSchema.Compare(baseline, changed);

        differences.Count.ShouldBe(1);
        differences[0].ShouldStartWith("DEĞİŞTİ");
        differences[0].ShouldContain("TestRoot/Items.Weight");
        differences[0].ShouldContain("System.Decimal?");
        differences[0].ShouldContain("System.Int32?");
    }

    [Fact]
    public void A_removed_field_and_a_removed_marker_should_be_reported()
    {
        var baseline = Describe(SyncEventTestVariant.Marked);
        var changed = Describe(SyncEventTestVariant.Unmarked);

        var differences = SyncEventSchema.Compare(baseline, changed);

        differences.ShouldAllBe(x => x.StartsWith("DEĞİŞTİ"));
        differences.Any(x => x.Contains("TestRoot.Price")).ShouldBeTrue();
        differences.Any(x => x.Contains("TestRoot/Items.Quantity")).ShouldBeTrue();
    }

    [Fact]
    public void The_description_should_show_marked_values_and_owned_structure()
    {
        var lines = Describe(SyncEventTestVariant.Marked);

        lines.ShouldContain("TestRoot.Price | System.Decimal | required | syncDefault=7.5");
        lines.ShouldContain("TestRoot.Status | Restaurant.Sync.Tests.Events.SyncEventTestStatus | required | syncDefault=1");
        lines.ShouldContain("TestRoot.Discount | System.Decimal? | nullable | syncDefault=5");
        lines.ShouldContain("TestRoot.Note | System.String | nullable | syncDefault=-");
        lines.ShouldContain("TestRoot/Items | owned-collection");
        lines.ShouldNotContain(x => x.Contains("RootId"));
    }

    private static IReadOnlyList<string> Describe(SyncEventTestVariant variant)
    {
        using var context = SyncEventTestDbContext.Create(variant);

        return SyncEventSchema.Describe("TestRoot", context.Model.FindEntityType(typeof(SyncEventTestRoot))!);
    }
}
