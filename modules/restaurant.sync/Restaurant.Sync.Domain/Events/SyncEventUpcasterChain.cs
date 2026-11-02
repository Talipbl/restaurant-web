using System.Collections.Generic;
using System.Linq;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Restaurant.Sync.Bootstrap;
using Volo.Abp.DependencyInjection;

namespace Restaurant.Sync.Events;

/// <summary>Bir olay tipinin okunabilir sürümleri arasında yükseltici bulunmayan halka.</summary>
public sealed record SyncEventChainGap(string EventType, int FromVersion)
{
    public override string ToString()
        => $"'{EventType}' olay tipi için v{FromVersion} → v{FromVersion + 1} yükselticisi yok.";
}

/// <summary>
/// Bir olay tipinin eski sürümlü gövdesini yükselticilerle bugünkü sürüme çevirir. Zincirde eksik
/// halka olması açılışı durdurmaz: eksik log'a yazılır ve yalnız o halkadan geçmesi gereken olaylar
/// okunamaz sayılır.
/// </summary>
public class SyncEventUpcasterChain : ISingletonDependency
{
    private readonly Dictionary<(string EventType, int FromVersion), ISyncEventUpcaster> _upcasters = new();

    public SyncEventUpcasterChain(IOptions<SyncEventOptions> options, ILogger<SyncEventUpcasterChain> logger)
    {
        var gaps = new List<SyncEventChainGap>();

        foreach (var upcaster in options.Value.Upcasters)
        {
            if (!_upcasters.TryAdd((upcaster.EventType, upcaster.FromVersion), upcaster))
            {
                logger.LogWarning(
                    "'{EventType}' olay tipi için v{FromVersion} yükselticisi birden fazla kayıtlı; ilki kullanılır.",
                    upcaster.EventType, upcaster.FromVersion);
            }
        }

        foreach (var registration in options.Value.EventTypes.Values.OrderBy(x => x.EventType, System.StringComparer.Ordinal))
        {
            for (var version = registration.OldestReadableVersion; version < registration.CurrentVersion; version++)
            {
                if (!_upcasters.ContainsKey((registration.EventType, version)))
                {
                    gaps.Add(new SyncEventChainGap(registration.EventType, version));
                }
            }
        }

        Gaps = gaps;

        foreach (var gap in gaps)
        {
            logger.LogError(
                "Olay yükseltici zincirinde eksik halka: '{EventType}' olay tipi v{FromVersion} → v{ToVersion}. " +
                "Bu halkadan geçmesi gereken olaylar geçici reddedilir.",
                gap.EventType, gap.FromVersion, gap.FromVersion + 1);
        }
    }

    /// <summary>Okunabilir sürümler arasında yükseltici bulunmayan halkalar; boşsa zincir eksiksizdir.</summary>
    public IReadOnlyList<SyncEventChainGap> Gaps { get; }

    /// <summary>
    /// Gövdeyi <paramref name="fromVersion"/>'dan olay tipinin bugünkü sürümüne çevirir. Yolda eksik
    /// halka varsa <c>false</c> döner. Giriş gövdesi değiştirilmez.
    /// </summary>
    public bool TryUpgrade(SyncEventRegistration registration, int fromVersion, BootstrapRow body, out BootstrapRow upgraded)
    {
        upgraded = SyncEventReader.Clone(body);

        for (var version = fromVersion; version < registration.CurrentVersion; version++)
        {
            if (!_upcasters.TryGetValue((registration.EventType, version), out var upcaster))
            {
                return false;
            }

            upgraded = upcaster.Upcast(upgraded);
        }

        return true;
    }
}
