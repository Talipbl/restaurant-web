using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using System;
using System.Threading;
using System.Threading.Tasks;

namespace Restaurant.Sync.Bootstrap;

/// <summary>
/// bkz. REST-319 Faz 6 - başlangıç aktarımını koşturan döngü.
///
/// <para>
/// Döngü provizyonlanmamış kutuda SONLANMAZ, bekler: enrollment aynı süreçte tamamlandığında
/// aktarımın kendiliğinden başlaması gerekir (katalog kanalında bir kez bu tuzağa düşüldü).
/// </para>
///
/// <para>
/// <c>Ready</c> olduktan sonra da durmaz: kutu artık yöneticinin aktivasyonunu bekliyor ve
/// aktivasyon heartbeat ile öğrenilip kimlik dosyasına yazılıyor. O an geldiğinde tur
/// <c>NotNeeded</c> döner ve döngü uykuya geçer. Tamamlanmış bir koşuyu yeniden çalıştırmak
/// yan etkisizdir (kabul kriteri 6).
/// </para>
/// </summary>
public class BootstrapWorker : BackgroundService
{
    private readonly BootstrapOrchestrator _orchestrator;
    private readonly BootstrapSyncOptions _options;

    public ILogger<BootstrapWorker> Logger { get; set; }

    public BootstrapWorker(BootstrapOrchestrator orchestrator, IOptions<BootstrapSyncOptions> options)
    {
        _orchestrator = orchestrator;
        _options = options.Value;

        Logger = NullLogger<BootstrapWorker>.Instance;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!_options.IsConfigured)
        {
            Logger.LogWarning("Başlangıç aktarımı yapılandırılmadığı için başlatılmadı (CloudBaseUrl).");
            return;
        }

        var failureDelay = _options.BaseRetryDelay;

        while (!stoppingToken.IsCancellationRequested)
        {
            TimeSpan delay;

            try
            {
                var result = await _orchestrator.RunOnceAsync(stoppingToken);

                switch (result.Status)
                {
                    case BootstrapOrchestrationStatus.NotProvisioned:
                        delay = _options.ProvisioningPollInterval;
                        break;

                    case BootstrapOrchestrationStatus.Revoked:
                        Logger.LogError("Kutunun kimliği iptal edilmiş; başlangıç aktarımı durduruldu.");
                        return;

                    case BootstrapOrchestrationStatus.NotNeeded:
                    case BootstrapOrchestrationStatus.Ready:
                        failureDelay = _options.BaseRetryDelay;
                        delay = _options.ReadyPollInterval;
                        break;

                    case BootstrapOrchestrationStatus.Rejected:
                        // Yeniden denemenin anlamı var: eksik bölüm bulutta yeni bir paket
                        // üretilerek düzeltilir ve kutu bir sonraki turda onu görür.
                        delay = _options.MaxRetryDelay;
                        break;

                    default:
                        delay = _options.PollInterval;
                        break;
                }
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception exception)
            {
                // Döngü ölmemeli: sessizce duran bir aktarım, şubenin hiç açılmaması demektir.
                Logger.LogError(exception, "Başlangıç aktarımı turu hata verdi.");

                delay = failureDelay;
                failureDelay = Min(failureDelay + failureDelay, _options.MaxRetryDelay);
            }

            try
            {
                await Task.Delay(delay, stoppingToken);
            }
            catch (OperationCanceledException)
            {
                break;
            }
        }
    }

    private static TimeSpan Min(TimeSpan left, TimeSpan right) => left < right ? left : right;
}
