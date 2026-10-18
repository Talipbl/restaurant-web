using Restaurant.Sync.Bootstrap;
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Volo.Abp.DependencyInjection;

namespace Restaurant.Sync.Tests.Bootstrap;

/// <summary>
/// Yazılan partileri kaydeden ve kesinti taklidi yapan test dinleyicisi.
///
/// <para>
/// "Kontrol noktasından önce dur" yazımın ortasındaki kesintinin, "commit'ten sonra dur" süreç ölümünün
/// karşılığıdır. İkisi de tek seferliktir: devam koşusu aynı noktada yeniden durmaz.
/// </para>
///
/// <para>
/// <b>Singleton</b> ve genel setter'lı özelliği yok: test yapılandırır, motor aynı örneği görür; konteyner
/// özellik enjeksiyonu yapamaz (<c>docs/pitfalls.md</c> → test ikizi kendini enjekte eder).
/// </para>
/// </summary>
[ExposeServices(typeof(IBootstrapPartitionListener), typeof(RecordingBootstrapPartitionListener))]
public class RecordingBootstrapPartitionListener : IBootstrapPartitionListener, ISingletonDependency
{
    private readonly ConcurrentQueue<BootstrapPartitionInfo> _written = new();
    private readonly ConcurrentQueue<BootstrapPartitionInfo> _committed = new();
    private (string Section, int Partition)? _failBeforeCheckpoint;
    private (string Section, int Partition)? _failAfterCommit;
    private Func<BootstrapPartitionInfo, Task>? _onCommitted;

    /// <summary>Satırları yazılmış partiler (commit edilmemiş olanlar dâhil).</summary>
    public IReadOnlyList<BootstrapPartitionInfo> Written => _written.ToArray();

    /// <summary>Commit edilmiş partiler.</summary>
    public IReadOnlyList<BootstrapPartitionInfo> Committed => _committed.ToArray();

    public IReadOnlyList<BootstrapPartitionInfo> CommittedIn(string sectionName) =>
        _committed.Where(x => x.SectionName == sectionName).ToList();

    /// <summary>Bu partinin satırları yazıldıktan sonra, kontrol noktası güncellenmeden önce kesinti.</summary>
    public void FailBeforeCheckpoint(string sectionName, int partitionIndex) =>
        _failBeforeCheckpoint = (sectionName, partitionIndex);

    /// <summary>Bu parti commit edildikten sonra kesinti (süreç ölümü).</summary>
    public void FailAfterCommit(string sectionName, int partitionIndex) =>
        _failAfterCommit = (sectionName, partitionIndex);

    /// <summary>Her commit'ten sonra çağrılır; ilerlemeyi parti arasında okumak için.</summary>
    public void OnCommitted(Func<BootstrapPartitionInfo, Task> callback) => _onCommitted = callback;

    public void Reset()
    {
        _written.Clear();
        _committed.Clear();
        _failBeforeCheckpoint = null;
        _failAfterCommit = null;
        _onCommitted = null;
    }

    public Task OnPartitionWrittenAsync(BootstrapPartitionInfo partition, CancellationToken cancellationToken = default)
    {
        _written.Enqueue(partition);

        if (_failBeforeCheckpoint is { } target && Matches(target, partition))
        {
            _failBeforeCheckpoint = null;
            throw new SimulatedInterruptionException(partition, beforeCheckpoint: true);
        }

        return Task.CompletedTask;
    }

    public async Task OnPartitionCommittedAsync(BootstrapPartitionInfo partition, CancellationToken cancellationToken = default)
    {
        _committed.Enqueue(partition);

        if (_onCommitted != null)
        {
            await _onCommitted(partition);
        }

        if (_failAfterCommit is { } target && Matches(target, partition))
        {
            _failAfterCommit = null;
            throw new SimulatedInterruptionException(partition, beforeCheckpoint: false);
        }
    }

    private static bool Matches((string Section, int Partition) target, BootstrapPartitionInfo partition) =>
        target.Section == partition.SectionName && target.Partition == partition.PartitionIndex;
}

/// <summary>Testin kurduğu kesinti; gerçek bir hata değil.</summary>
public sealed class SimulatedInterruptionException : Exception
{
    public SimulatedInterruptionException(BootstrapPartitionInfo partition, bool beforeCheckpoint)
        : base($"Kesinti taklidi: {partition.SectionName} bölümü, parti {partition.PartitionIndex}, " +
               (beforeCheckpoint ? "kontrol noktasından önce." : "commit'ten sonra."))
    {
    }
}
