using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.Extensions.Options;
using Restaurant.Sync.Bootstrap;
using Restaurant.Sync.Events;
using Shouldly;
using Xunit;

namespace Restaurant.Sync.Tests.Events;

/// <summary>
/// Bir olay tipinin bir şema sürümünden saklanmış gövdesi. Dosya yoksa test kırılır ve EF
/// metadata'sından üretilmiş bir aday <c>&lt;tip&gt;.v&lt;N&gt;.received.json</c> olarak yazılır;
/// geliştirici adayı inceleyip <c>&lt;tip&gt;.v&lt;N&gt;.json</c> adıyla kabul eder.
/// </summary>
public static class SyncEventGoldenSamples
{
    public static string FileName(string eventType, int version) => $"{eventType}.v{version}.json";

    public static string CandidateName(string eventType, int version) => $"{eventType}.v{version}.received.json";

    /// <summary>Verilen kayıtların destek penceresindeki her sürümü için örneği olmayanları adıyla döner ve adayını yazar.</summary>
    public static IReadOnlyList<string> WriteCandidatesForMissing(
        IEnumerable<SyncEventRegistration> registrations,
        Func<SyncEventRegistration, IEntityType> entityTypeOf,
        string goldenDirectory,
        string candidateDirectory)
    {
        var missing = new List<string>();

        foreach (var registration in registrations.OrderBy(x => x.EventType, StringComparer.Ordinal))
        {
            for (var version = registration.OldestReadableVersion; version <= registration.CurrentVersion; version++)
            {
                if (File.Exists(Path.Combine(goldenDirectory, FileName(registration.EventType, version))))
                {
                    continue;
                }

                var candidate = Generate(entityTypeOf(registration), registration.EventType);
                Directory.CreateDirectory(candidateDirectory);
                File.WriteAllText(
                    Path.Combine(candidateDirectory, CandidateName(registration.EventType, version)),
                    JsonSerializer.Serialize(candidate, Indented) + "\n",
                    new UTF8Encoding(false));

                missing.Add($"{registration.EventType} v{version}");
            }
        }

        return missing;
    }

    public static BootstrapRow Load(string goldenDirectory, string eventType, int version)
    {
        var json = File.ReadAllText(Path.Combine(goldenDirectory, FileName(eventType, version)));

        return JsonSerializer.Deserialize<BootstrapRow>(json, BootstrapJson.Options)!;
    }

    private static readonly JsonSerializerOptions Indented = new(BootstrapJson.Options) { WriteIndented = true };

    /* ========================================
     * ADAY ÜRETİMİ
     * ======================================== */

    /// <summary>Her alan için varsayılan olmayan sabit bir değer; her owned koleksiyonda bir çocuk.</summary>
    public static BootstrapRow Generate(IEntityType entityType, string path)
    {
        var row = new BootstrapRow();
        var ownership = entityType.FindOwnership();

        foreach (var property in entityType.GetProperties())
        {
            if (property.IsShadowProperty() && ownership != null && ownership.Properties.Contains(property))
            {
                continue;
            }

            row.Values[property.Name] = JsonSerializer.SerializeToElement(
                SampleValue(property, $"{path}.{property.Name}"), property.ClrType, BootstrapJson.Options);
        }

        foreach (var navigation in entityType.GetNavigations().Where(n => n.TargetEntityType.IsOwned()))
        {
            row.Owned[navigation.Name] = [Generate(navigation.TargetEntityType, $"{path}/{navigation.Name}")];
        }

        return row;
    }

    private static object? SampleValue(IProperty property, string path)
    {
        var type = Nullable.GetUnderlyingType(property.ClrType) ?? property.ClrType;

        if (type == typeof(Guid)) return new Guid(MD5.HashData(Encoding.UTF8.GetBytes(path)));
        if (type == typeof(string)) return "örnek-" + property.Name;
        if (type == typeof(bool)) return true;
        if (type == typeof(int)) return 7;
        if (type == typeof(long)) return 7L;
        if (type == typeof(short)) return (short)7;
        if (type == typeof(byte)) return (byte)7;
        if (type == typeof(decimal)) return 12.5m;
        if (type == typeof(double)) return 1.5d;
        if (type == typeof(float)) return 1.5f;
        if (type == typeof(DateTime)) return new DateTime(2026, 1, 2, 3, 4, 5, DateTimeKind.Utc);
        if (type == typeof(DateTimeOffset)) return new DateTimeOffset(2026, 1, 2, 3, 4, 5, TimeSpan.Zero);
        if (type == typeof(TimeSpan)) return TimeSpan.FromMinutes(90);
        if (type == typeof(DateOnly)) return new DateOnly(2026, 1, 2);
        if (type == typeof(TimeOnly)) return new TimeOnly(3, 4, 5);
        if (type == typeof(byte[])) return new byte[] { 1, 2, 3 };

        if (type.IsEnum)
        {
            return Enum.GetValues(type).Cast<object>().FirstOrDefault(x => Convert.ToInt64(x) != 0)
                   ?? Enum.GetValues(type).GetValue(0);
        }

        // Sözlük ve liste gibi JSON olarak saklanan koleksiyonlar boş örnekle yazılır.
        if (typeof(IEnumerable).IsAssignableFrom(type) && type.GetConstructor(Type.EmptyTypes) != null)
        {
            return Activator.CreateInstance(type);
        }

        throw new NotSupportedException(
            $"{path}: '{property.ClrType}' tipi için örnek değer üretilemiyor; SyncEventGoldenSamples.SampleValue'a ekleyin.");
    }
}

public class SyncEventGoldenSamples_Tests : SyncIntegrationTestBase
{
    private static string GoldenDirectory => Path.Combine(AppContext.BaseDirectory, "Events", "Golden");

    private static string SourceGoldenDirectory => Path.Combine(SyncEventSchema.SourceDirectory(), "Golden");

    private async Task<Dictionary<string, IEntityType>> EntityTypesAsync()
    {
        var result = new Dictionary<string, IEntityType>(StringComparer.Ordinal);

        foreach (var registration in GetRequiredService<IOptions<SyncEventOptions>>().Value.EventTypes.Values)
        {
            await WithUnitOfWorkAsync(async () =>
            {
                var dbContext = await BootstrapDbContextResolver.GetDbContextAsync(ServiceProvider, registration.ClrType);
                result[registration.EventType] = dbContext.Model.FindEntityType(registration.ClrType)!;
            });
        }

        return result;
    }

    /* AC-27 */

    [Fact]
    public async Task Every_event_type_should_have_a_golden_sample_for_each_readable_version_and_read_as_applicable()
    {
        var options = GetRequiredService<IOptions<SyncEventOptions>>().Value;
        var entityTypes = await EntityTypesAsync();

        var missing = SyncEventGoldenSamples.WriteCandidatesForMissing(
            options.EventTypes.Values, r => entityTypes[r.EventType], GoldenDirectory, SourceGoldenDirectory);

        missing.ShouldBeEmpty(
            "Altın örneği olmayan olay tipi var. Aday dosyalar Events/Golden altına *.received.json olarak yazıldı; " +
            "inceleyip .received uzantısını silerek kabul edin: " + string.Join(", ", missing));

        var reader = GetRequiredService<SyncEventReader>();
        var notApplicable = new List<string>();

        foreach (var registration in options.EventTypes.Values.OrderBy(x => x.EventType, StringComparer.Ordinal))
        {
            for (var version = registration.OldestReadableVersion; version <= registration.CurrentVersion; version++)
            {
                var body = SyncEventGoldenSamples.Load(GoldenDirectory, registration.EventType, version);
                var decision = reader.Read(
                    SyncEventTestKit.Event(body, version, registration.EventType),
                    entityTypes[registration.EventType].Model);

                if (decision.Outcome != SyncEventReadOutcome.Applicable)
                {
                    notApplicable.Add(
                        $"{registration.EventType} v{version}: {decision.Outcome} {decision.ReasonCode} " +
                        string.Join(",", decision.MissingFields));
                }
            }
        }

        notApplicable.ShouldBeEmpty(string.Join(Environment.NewLine, notApplicable));
    }

    /* AC-28 */

    [Fact]
    public void A_registered_event_type_without_a_golden_sample_should_be_reported_and_get_a_candidate()
    {
        var empty = Directory.CreateTempSubdirectory("golden-empty").FullName;
        var candidates = Directory.CreateTempSubdirectory("golden-candidates").FullName;

        try
        {
            using var context = SyncEventTestDbContext.Create();
            var entityType = context.Model.FindEntityType(typeof(SyncEventTestRoot))!;
            var registration = SyncEventTestKit.Options(currentVersion: 3).EventTypes[SyncEventTestKit.EventType];

            var missing = SyncEventGoldenSamples.WriteCandidatesForMissing(
                [registration], _ => entityType, empty, candidates);

            missing.ShouldBe(new[] { "TestRoot v1", "TestRoot v2", "TestRoot v3" });

            // Üretilen aday, modeli bugünkü hâliyle okunabilir bir gövde olmalı.
            var candidate = JsonSerializer.Deserialize<BootstrapRow>(
                File.ReadAllText(Path.Combine(candidates, "TestRoot.v3.received.json")), BootstrapJson.Options)!;

            var decision = SyncEventTestKit.Reader(SyncEventTestKit.Options(currentVersion: 3).WithNoopUpcasters(1, 2))
                .Read(SyncEventTestKit.Event(candidate, version: 3), entityType.Model);

            decision.Outcome.ShouldBe(SyncEventReadOutcome.Applicable);
            decision.DefaultedFields.ShouldBeEmpty();
            decision.NulledFields.ShouldBeEmpty();
            candidate.Owned["Items"].Count.ShouldBe(1);
        }
        finally
        {
            Directory.Delete(empty, recursive: true);
            Directory.Delete(candidates, recursive: true);
        }
    }

    [Fact]
    public void An_existing_golden_sample_should_not_be_reported_as_missing()
    {
        var directory = Directory.CreateTempSubdirectory("golden-present").FullName;

        try
        {
            File.WriteAllText(Path.Combine(directory, SyncEventGoldenSamples.FileName("TestRoot", 1)), "{}");
            using var context = SyncEventTestDbContext.Create();
            var entityType = context.Model.FindEntityType(typeof(SyncEventTestRoot))!;
            var registration = SyncEventTestKit.Options().EventTypes[SyncEventTestKit.EventType];

            SyncEventGoldenSamples.WriteCandidatesForMissing([registration], _ => entityType, directory, directory)
                .ShouldBeEmpty();
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }
}
