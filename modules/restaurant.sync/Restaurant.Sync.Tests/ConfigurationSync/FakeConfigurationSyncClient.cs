using Restaurant.Sync.Configuration;
using Restaurant.Sync.Dtos;
using Restaurant.Sync.Runtime;
using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace Restaurant.Sync.Tests.ConfigurationSync;

/// <summary>
/// bkz. REST-326 - bulut ucunun test ikizi. Gerçeği HTTP ister; burada ölçmek istediğimiz şey
/// taşıma değil, kutunun gelen snapshot'a nasıl davrandığı.
/// </summary>
public sealed class FakeConfigurationSyncClient : IConfigurationSyncClient
{
    private readonly Queue<ConfigurationSnapshotDto> _responses = new();

    public int FetchCount { get; private set; }

    /// <summary>Kutunun gönderdiği son <c>KnownHash</c>; "değişmedi" kısayolunu sınamak için.</summary>
    public string? LastKnownHash { get; private set; }

    public bool FailNextFetch { get; set; }

    public void Reset()
    {
        _responses.Clear();
        FetchCount = 0;
        LastKnownHash = null;
        FailNextFetch = false;
    }

    public void Enqueue(ConfigurationSnapshotDto response) => _responses.Enqueue(response);

    /// <summary>Özeti İÇERİKTEN hesaplayan, yani bulutun yaptığını yapan bir cevap.</summary>
    public static ConfigurationSnapshotDto Snapshot(
        DateTime version,
        List<ConfigurationSettingDto>? settings = null,
        List<ConfigurationFeatureDto>? features = null,
        ConfigurationBranchSecurityDto? branchSecurity = null,
        ConfigurationBranchDayDto? branchDay = null)
    {
        var snapshot = new ConfigurationSnapshotDto
        {
            Accepted = true,
            IsEnabled = true,
            ProtocolVersion = ConfigurationSyncConsts.ProtocolVersion,
            ServerTime = version,
            Version = version,
            Settings = settings ?? new List<ConfigurationSettingDto>(),
            Features = features ?? new List<ConfigurationFeatureDto>(),
            BranchSecurity = branchSecurity,
            BranchDay = branchDay
        };

        snapshot.Hash = ConfigurationSnapshotHasher.Compute(snapshot);

        return snapshot;
    }

    public Task<ConfigurationSnapshotDto> FetchAsync(
        string? knownHash, CancellationToken cancellationToken = default)
    {
        FetchCount++;
        LastKnownHash = knownHash;

        if (FailNextFetch)
        {
            FailNextFetch = false;
            throw new TimeoutException("Bulut erişilemez taklidi.");
        }

        if (_responses.Count > 0)
        {
            return Task.FromResult(_responses.Dequeue());
        }

        // Sıra boşsa "kanal kapalı" dönüyoruz: test kurmadığı bir turu kazara uygulamasın.
        return Task.FromResult(new ConfigurationSnapshotDto
        {
            Accepted = true,
            IsEnabled = false,
            ProtocolVersion = ConfigurationSyncConsts.ProtocolVersion,
            ServerTime = DateTime.UtcNow,
            Version = DateTime.UtcNow
        });
    }
}
