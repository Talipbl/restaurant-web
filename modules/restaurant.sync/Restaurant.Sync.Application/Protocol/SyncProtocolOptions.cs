using Restaurant.Sync.BranchCommands;
using Restaurant.Sync.Configuration;
using Restaurant.Sync.Definition;
using System;
using System.Collections.Generic;

namespace Restaurant.Sync.Protocol;

/// <summary>
/// Bulutun her aşağı kanal için kabul ettiği protokol sürümü aralığı. Aralıktaki her kutu
/// kendi sürümüyle yanıtlanır; aralığın dışındaki kutu reddedilir.
/// </summary>
public class SyncProtocolOptions
{
    public Dictionary<string, SyncProtocolRange> Channels { get; } = new(StringComparer.Ordinal)
    {
        [SyncProtocolChannel.Definition] = new(DefinitionSyncConsts.ProtocolVersion, DefinitionSyncConsts.ProtocolVersion),
        [SyncProtocolChannel.Configuration] = new(ConfigurationSyncConsts.ProtocolVersion, ConfigurationSyncConsts.ProtocolVersion),
        [SyncProtocolChannel.BranchCommand] = new(BranchCommandConsts.ProtocolVersion, BranchCommandConsts.ProtocolVersion)
    };

    public SyncProtocolRange Get(string channel) =>
        Channels.TryGetValue(channel, out var range)
            ? range
            : throw new InvalidOperationException($"{channel} kanalının protokol aralığı tanımlı değil.");
}

/// <param name="Current">Bulutun konuşabildiği en yüksek sürüm; ret yanıtında bu bildirilir.</param>
/// <param name="MinSupported">Bulutun hâlâ anlayabildiği en düşük sürüm.</param>
public sealed record SyncProtocolRange(int Current, int MinSupported)
{
    public bool Accepts(int boxVersion) => boxVersion >= MinSupported && boxVersion <= Current;
}
