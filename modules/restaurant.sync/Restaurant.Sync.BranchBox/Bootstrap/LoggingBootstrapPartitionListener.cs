using Microsoft.Extensions.Logging;
using System.Threading;
using System.Threading.Tasks;
using Volo.Abp.DependencyInjection;

namespace Restaurant.Sync.Bootstrap;

/// <summary>
/// Her kalıcı partiyi Information düzeyinde günlüğe yazar: bölüm, parti sırası, kök ve kayıt sayısı,
/// süre. Aktarımın hızı ve takılıp takılmadığı kutu günlüğünden bununla okunur.
/// </summary>
[ExposeServices(typeof(IBootstrapPartitionListener))]
public class LoggingBootstrapPartitionListener : IBootstrapPartitionListener, ITransientDependency
{
    private readonly ILogger<LoggingBootstrapPartitionListener> _logger;

    public LoggingBootstrapPartitionListener(ILogger<LoggingBootstrapPartitionListener> logger)
    {
        _logger = logger;
    }

    public Task OnPartitionWrittenAsync(BootstrapPartitionInfo partition, CancellationToken cancellationToken = default) =>
        Task.CompletedTask;

    public Task OnPartitionCommittedAsync(BootstrapPartitionInfo partition, CancellationToken cancellationToken = default)
    {
        _logger.LogInformation(
            "Başlangıç aktarımı partisi kalıcı oldu: bölüm {Section}, parti {PartitionIndex}, {RootCount} kök, {RecordCount} kayıt, bölüm toplamı {SectionAppliedRecordCount}, {ElapsedMilliseconds} ms.",
            partition.SectionName,
            partition.PartitionIndex,
            partition.RootCount,
            partition.RecordCount,
            partition.SectionAppliedRecordCount,
            (long)partition.Elapsed.TotalMilliseconds);

        return Task.CompletedTask;
    }
}
