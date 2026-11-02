using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.Extensions.Options;
using Restaurant.Shared.Sync;
using Restaurant.Sync.Bootstrap;
using Volo.Abp.DependencyInjection;

namespace Restaurant.Sync.Events;

/// <summary>
/// Bulutun bir olayı okuma kararı. Sıra: zarf, özet, olay tipi, şema sürümü penceresi, gövdenin
/// bugünkü sürüme çevrilmesi, eksik alanların doldurulması. İlk uyan adım kararı verir.
/// </summary>
public class SyncEventReader : ISingletonDependency
{
    private static readonly JsonElement JsonNull = JsonSerializer.SerializeToElement<object?>(null);

    private readonly SyncEventOptions _options;
    private readonly SyncEventUpcasterChain _chain;

    public SyncEventReader(IOptions<SyncEventOptions> options, SyncEventUpcasterChain chain)
    {
        _options = options.Value;
        _chain = chain;
    }

    /// <summary>
    /// Olay tipinin kaydını verir; bulut tanımıyorsa <c>null</c>. Çağıran, olayın gövdesini
    /// okuyabilmek için kaydın aggregate'inin yaşadığı modeli buradan bulur.
    /// </summary>
    public SyncEventRegistration? FindRegistration(string? eventType)
        => eventType != null && _options.EventTypes.TryGetValue(eventType, out var registration) ? registration : null;

    /// <summary>Bulutun tanıdığı bütün olay tipleri.</summary>
    public IEnumerable<SyncEventRegistration> Registrations => _options.EventTypes.Values;

    /// <param name="event">Telden çözülmüş olay; zarfı ya da gövdesi <c>null</c> gelebilir.</param>
    /// <param name="model">Olay tipinin aggregate'ini tanıyan EF modeli.</param>
    public SyncEventReadDecision Read(SyncEvent @event, IModel model)
    {
        var envelope = @event.Envelope;

        if (envelope == null)
        {
            return SyncEventReadDecision.Permanent(SyncErrorCodes.EventEnvelopeInvalid, [nameof(SyncEvent.Envelope)]);
        }

        var emptyFields = envelope.FindEmptyFields();

        if (emptyFields.Count > 0)
        {
            return SyncEventReadDecision.Permanent(SyncErrorCodes.EventEnvelopeInvalid, emptyFields);
        }

        // Telde null gelen gövde ya da gövde parçası özetlenemez; istisna çağırana geçici hata gibi görünürdü.
        if (!IsWellFormed(@event.Body)
            || !string.Equals(SyncEventPayloadHasher.Compute(@event.Body), envelope.PayloadHash, StringComparison.OrdinalIgnoreCase))
        {
            return SyncEventReadDecision.Permanent(SyncErrorCodes.EventPayloadHashMismatch);
        }

        var registration = FindRegistration(envelope.EventType);

        if (registration == null)
        {
            return SyncEventReadDecision.Transient(SyncErrorCodes.EventTypeUnknown);
        }

        var version = envelope.SchemaVersion!.Value;

        if (version > registration.CurrentVersion)
        {
            return SyncEventReadDecision.Transient(SyncErrorCodes.EventSchemaVersionTooNew);
        }

        if (version < registration.OldestReadableVersion)
        {
            return SyncEventReadDecision.Transient(SyncErrorCodes.EventSchemaVersionTooOld);
        }

        var entityType = model.FindEntityType(registration.ClrType)
                         ?? throw new InvalidOperationException(
                             $"'{registration.ClrType.FullName}' olay tipi '{registration.EventType}' için verilen modelde yok.");

        if (!_chain.TryUpgrade(registration, version, @event.Body, out var body))
        {
            return SyncEventReadDecision.Transient(SyncErrorCodes.EventUpcasterMissing);
        }

        var scan = new FieldScan();
        ScanRow(entityType, body, string.Empty, scan);

        return scan.Missing.Count > 0
            ? SyncEventReadDecision.Hold(scan.Missing)
            : SyncEventReadDecision.Applicable(body, scan.Defaulted, scan.Nulled);
    }

    /* ========================================
     * EKSİK ALAN KURALI
     * ======================================== */

    private sealed class FieldScan
    {
        public List<string> Missing { get; } = new();
        public List<string> Defaulted { get; } = new();
        public List<string> Nulled { get; } = new();
    }

    /// <summary>
    /// Modeldeki her alan için: gövdede varsa dokunulmaz (<c>null</c> dâhil); yoksa işaretteki değer
    /// yazılır; işaret de yoksa ve alan boş olabiliyorsa <c>null</c> yazılır; ikisi de değilse alan eksik sayılır.
    /// </summary>
    private static void ScanRow(IEntityType entityType, BootstrapRow row, string path, FieldScan scan)
    {
        var ownership = entityType.FindOwnership();

        foreach (var property in entityType.GetProperties())
        {
            // Sahibine bağlanan shadow anahtarı serileştirici yazmaz; kök üzerinden EF kurar.
            if (property.IsShadowProperty() && ownership != null && ownership.Properties.Contains(property))
            {
                continue;
            }

            if (row.Values.ContainsKey(property.Name))
            {
                continue;
            }

            var marker = property.FindRuntimeAnnotation(SyncDefaultAnnotation.Name);

            if (marker != null)
            {
                row.Values[property.Name] = JsonSerializer.SerializeToElement(
                    marker.Value, property.ClrType, BootstrapJson.Options);
                scan.Defaulted.Add(path + property.Name);
            }
            else if (property.IsNullable)
            {
                row.Values[property.Name] = JsonNull;
                scan.Nulled.Add(path + property.Name);
            }
            else
            {
                scan.Missing.Add(path + property.Name);
            }
        }

        foreach (var navigation in entityType.GetNavigations().Where(n => n.TargetEntityType.IsOwned()))
        {
            // Eksik bir owned koleksiyonu boş saymak siparişi satırsız yazardı: sessiz yanlış veri.
            if (!row.Owned.TryGetValue(navigation.Name, out var children))
            {
                scan.Missing.Add(path + navigation.Name);
                continue;
            }

            for (var i = 0; i < children.Count; i++)
            {
                var childPath = navigation.IsCollection
                    ? $"{path}{navigation.Name}[{i}]."
                    : $"{path}{navigation.Name}.";

                ScanRow(navigation.TargetEntityType, children[i], childPath, scan);
            }
        }
    }

    private static bool IsWellFormed(BootstrapRow? row)
        => row is { Values: not null, Owned: not null }
           && row.Owned.Values.All(children => children != null && children.All(IsWellFormed));

    /// <summary>Gövdenin kopyası: okuma, çağıranın elindeki olayı değiştirmez.</summary>
    internal static BootstrapRow Clone(BootstrapRow row)
    {
        var copy = new BootstrapRow();

        foreach (var (name, value) in row.Values)
        {
            copy.Values[name] = value;
        }

        foreach (var (name, children) in row.Owned)
        {
            copy.Owned[name] = children.Select(Clone).ToList();
        }

        return copy;
    }
}
