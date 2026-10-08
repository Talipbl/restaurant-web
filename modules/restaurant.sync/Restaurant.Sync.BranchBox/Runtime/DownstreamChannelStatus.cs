using Restaurant.Devices.ChannelHealth;
using System.Collections.Concurrent;
using Volo.Abp.DependencyInjection;

namespace Restaurant.Sync.Runtime;

/// <summary>
/// Aşağı kanalların bellekteki durumu: bulutun protokolü kutudan yeni mi, kutunun tanımayıp
/// atladığı kayıt sayısı, tanınmayan enum değeri taşıyan kayıt sayısı. Heartbeat bu durumu
/// kanal raporuna taşır.
///
/// <para>
/// Durum kalıcı DEĞİLDİR. Kutu yeniden başlarsa sayılar sıfırlanır ve ilk turda "kutu güncellenmeli"
/// durumu yeniden oluşur; kaybolan bilgi bulutta son heartbeat'in raporunda durur.
/// </para>
/// </summary>
public class DownstreamChannelStatus : ISingletonDependency
{
    private readonly ConcurrentDictionary<BranchBoxChannel, Entry> _entries = new();

    /// <summary>Bulut kanalda kutunun sürümünden yeni bir protokol bildirdi ve kutuyu reddetti.</summary>
    public void SetBoxOutdated(BranchBoxChannel channel, int cloudProtocolVersion)
    {
        var entry = EntryOf(channel);
        lock (entry)
        {
            entry.IsBoxOutdated = true;
            entry.CloudProtocolVersion = cloudProtocolVersion;
        }
    }

    /// <summary>Kanalın bir turu bulut tarafından kabul edildi; "kutu güncellenmeli" durumu biter.</summary>
    public void ClearBoxOutdated(BranchBoxChannel channel)
    {
        var entry = EntryOf(channel);
        lock (entry)
        {
            entry.IsBoxOutdated = false;
            entry.CloudProtocolVersion = 0;
        }
    }

    public void AddSkippedRecords(BranchBoxChannel channel, long count) =>
        Add(channel, count, skipped: true);

    public void AddUnknownEnumRecords(BranchBoxChannel channel, long count) =>
        Add(channel, count, skipped: false);

    public DownstreamChannelSnapshot Get(BranchBoxChannel channel)
    {
        var entry = EntryOf(channel);
        lock (entry)
        {
            return new DownstreamChannelSnapshot(
                entry.IsBoxOutdated, entry.CloudProtocolVersion, entry.SkippedRecordCount, entry.UnknownEnumRecordCount);
        }
    }

    private void Add(BranchBoxChannel channel, long count, bool skipped)
    {
        if (count <= 0)
        {
            return;
        }

        var entry = EntryOf(channel);
        lock (entry)
        {
            if (skipped)
            {
                entry.SkippedRecordCount += count;
            }
            else
            {
                entry.UnknownEnumRecordCount += count;
            }
        }
    }

    private Entry EntryOf(BranchBoxChannel channel) => _entries.GetOrAdd(channel, _ => new Entry());

    private sealed class Entry
    {
        public bool IsBoxOutdated;
        public int CloudProtocolVersion;
        public long SkippedRecordCount;
        public long UnknownEnumRecordCount;
    }
}

public sealed record DownstreamChannelSnapshot(
    bool IsBoxOutdated,
    int CloudProtocolVersion,
    long SkippedRecordCount,
    long UnknownEnumRecordCount);
