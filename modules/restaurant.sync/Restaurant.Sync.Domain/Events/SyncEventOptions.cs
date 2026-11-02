using System;
using System.Collections.Generic;

namespace Restaurant.Sync.Events;

/// <param name="EventType">Zarftaki olay tipi adı.</param>
/// <param name="ClrType">Olay tipinin gövdesini taşıyan aggregate root (EF entity tipi).</param>
/// <param name="CurrentVersion">Bulutun bildiği en yeni şema sürümü; 1'den başlar.</param>
public sealed record SyncEventRegistration(string EventType, Type ClrType, int CurrentVersion)
{
    /// <summary>Bulutun okuyabildiği en eski şema sürümü: en yeni sürüm ve ondan önceki iki sürüm.</summary>
    public int OldestReadableVersion => Math.Max(1, CurrentVersion - (SyncEventOptions.SupportedVersionCount - 1));
}

/// <summary>Bulutun tanıdığı olay tipleri ve sürüm yükselticileri.</summary>
public class SyncEventOptions
{
    /// <summary>Bulutun her olay tipi için okuduğu şema sürümü sayısı.</summary>
    public const int SupportedVersionCount = 3;

    public Dictionary<string, SyncEventRegistration> EventTypes { get; } = new(StringComparer.Ordinal);

    public List<ISyncEventUpcaster> Upcasters { get; } = new();

    public void AddEventType<TAggregate>(string eventType, int currentVersion = 1)
        => AddEventType(eventType, typeof(TAggregate), currentVersion);

    public void AddEventType(string eventType, Type aggregateType, int currentVersion = 1)
    {
        if (currentVersion < 1)
        {
            throw new ArgumentOutOfRangeException(nameof(currentVersion), currentVersion, "Şema sürümü 1'den başlar.");
        }

        EventTypes[eventType] = new SyncEventRegistration(eventType, aggregateType, currentVersion);
    }

    public void AddUpcaster(ISyncEventUpcaster upcaster) => Upcasters.Add(upcaster);
}
