using System.Threading;
using System.Threading.Tasks;

namespace Restaurant.Sync.Bootstrap;

/// <summary>
/// Başlangıç aktarımının parti olaylarını dinler. Bütün kayıtlı dinleyiciler sırayla çağrılır.
///
/// <para>
/// Üretimde parti başına süre ve kayıt günlüğünü yazar (<see cref="LoggingBootstrapPartitionListener"/>;
/// ölçüm raporunun parti süresi kaynağı). Testte kesinti taklidi için kullanılır: yazımdan sonra atılan
/// istisna yazımın ortasındaki kesintinin, commit'ten sonra atılan istisna süreç ölümünün karşılığıdır.
/// </para>
/// </summary>
public interface IBootstrapPartitionListener
{
    /// <summary>
    /// Partinin satırları yazıldı; kontrol noktası henüz güncellenmedi ve transaction açık. Buradan atılan
    /// istisna partiyi geri aldırır.
    /// </summary>
    Task OnPartitionWrittenAsync(BootstrapPartitionInfo partition, CancellationToken cancellationToken = default);

    /// <summary>Parti ve kontrol noktası commit edildi.</summary>
    Task OnPartitionCommittedAsync(BootstrapPartitionInfo partition, CancellationToken cancellationToken = default);
}
