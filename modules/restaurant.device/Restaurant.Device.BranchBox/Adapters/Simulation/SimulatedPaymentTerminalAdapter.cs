using Restaurant.Devices.Enums;
using System;
using System.Collections.Concurrent;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Options;
using Volo.Abp.DependencyInjection;

namespace Restaurant.Devices.Adapters.Simulation
{
    /// <summary>
    /// ÖKC/banka POS simülatörü. En önemli işi, üst katmanın <b>çift tahsilat üretmediğini</b>
    /// kanıtlayabilmektir:
    ///
    /// <list type="bullet">
    /// <item>Aynı <c>ClientRequestId</c> ile ikinci çağrı YENİ işlem açmaz, ilk işlemin sonucunu
    /// döndürür — gerçek sağlayıcıların idempotency davranışının taklidi.</item>
    /// <item>Geç başarı senaryosunda çağıran <c>Unknown</c> alır ama işlem cihazda ONAYLANMIŞTIR;
    /// <see cref="QueryStatusAsync"/> gerçek sonucu verir. "Unknown'ı otomatik tekrar etme"
    /// kuralının neden var olduğu bu senaryoda görünür.</item>
    /// </list>
    /// </summary>
    [ExposeServices(typeof(IDeviceAdapter), typeof(IPaymentTerminalAdapter))]
    public class SimulatedPaymentTerminalAdapter : IPaymentTerminalAdapter, ISingletonDependency
    {
        private readonly SimulatedDeviceRunner _runner;
        private readonly Func<DateTime> _clock;

        /// <summary>Sağlayıcı tarafındaki gerçek durum — çağırana ne dönüldüğünden bağımsızdır.</summary>
        private readonly ConcurrentDictionary<string, PaymentResult> _providerState = new();

        public SimulatedPaymentTerminalAdapter(IOptions<SimulatedDeviceOptions> options)
            : this(new SimulatedDeviceRunner(options.Value))
        {
        }

        public SimulatedPaymentTerminalAdapter(SimulatedDeviceRunner runner, Func<DateTime>? clock = null)
        {
            _runner = runner;
            _clock = clock ?? (() => DateTime.UtcNow);
        }

        public DeviceKind Kind => DeviceKind.PaymentTerminal;

        public string DriverKey => "simulator";

        /// <summary>Cihaza fiilen kaç işlem gittiği. Çift tahsilat testleri bunu doğrular.</summary>
        public int StartedTransactionCount { get; private set; }

        public Task<DeviceHealth> ProbeAsync(CancellationToken cancellationToken = default)
            => Task.FromResult(_runner.Probe());

        public async Task<PaymentResult> StartPaymentAsync(PaymentRequest request, CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(request);

            // Idempotency: aynı anahtarla gelen ikinci istek cihaza YENİ işlem göndermez.
            if (_providerState.TryGetValue(request.ClientRequestId, out var existing))
            {
                return existing;
            }

            var deviceResult = await _runner.RunAsync(cancellationToken);
            StartedTransactionCount++;

            var now = _clock();
            var providerOutcome = ToProviderOutcome(_runner.Options.Behavior);

            var providerResult = new PaymentResult
            {
                Outcome = providerOutcome,
                ProviderTransactionId = providerOutcome == PaymentOutcome.Approved
                    ? $"SIM-{request.ClientRequestId}"
                    : null,
                AuthorizationCode = providerOutcome == PaymentOutcome.Approved ? "SIMAUTH" : null,
                MaskedPan = providerOutcome == PaymentOutcome.Approved ? "**** **** **** 4242" : null,
                CompletedAt = now
            };

            _providerState[request.ClientRequestId] = providerResult;

            // Çağırana dönen sonuç, sağlayıcıdaki gerçek sonuçtan FARKLI olabilir - belirsizliğin
            // tanımı budur.
            return deviceResult.Status switch
            {
                DeviceOutcome.Succeeded => providerResult,
                DeviceOutcome.Failed => new PaymentResult
                {
                    Outcome = PaymentOutcome.Declined,
                    ErrorCode = deviceResult.ErrorCode,
                    Detail = deviceResult.Detail,
                    CompletedAt = now
                },
                _ => new PaymentResult
                {
                    Outcome = PaymentOutcome.Unknown,
                    Detail = deviceResult.Detail,
                    CompletedAt = now
                }
            };
        }

        public Task<PaymentResult> CancelAsync(string clientRequestId, CancellationToken cancellationToken = default)
        {
            var now = _clock();

            // Onaylanmış bir işlem iptal edilemez; iade ayrı bir işlemdir.
            if (_providerState.TryGetValue(clientRequestId, out var existing)
                && existing.Outcome == PaymentOutcome.Approved)
            {
                return Task.FromResult(existing);
            }

            var cancelled = new PaymentResult { Outcome = PaymentOutcome.Cancelled, CompletedAt = now };
            _providerState[clientRequestId] = cancelled;

            return Task.FromResult(cancelled);
        }

        public Task<PaymentResult> QueryStatusAsync(string clientRequestId, CancellationToken cancellationToken = default)
        {
            if (_providerState.TryGetValue(clientRequestId, out var existing))
            {
                return Task.FromResult(existing);
            }

            // Sağlayıcı böyle bir işlem tanımıyorsa, işlem hiç ulaşmamıştır.
            return Task.FromResult(new PaymentResult
            {
                Outcome = PaymentOutcome.Declined,
                ErrorCode = "Payment:NotFoundAtProvider",
                CompletedAt = _clock()
            });
        }

        public Task<PaymentResult> RefundAsync(RefundRequest request, CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(request);

            return Task.FromResult(new PaymentResult
            {
                Outcome = PaymentOutcome.Approved,
                ProviderTransactionId = $"SIM-REFUND-{request.ClientRequestId}",
                CompletedAt = _clock()
            });
        }

        private static PaymentOutcome ToProviderOutcome(SimulatedBehavior behavior)
        {
            return behavior switch
            {
                SimulatedBehavior.Failure => PaymentOutcome.Declined,
                // Cihaz cevap vermedi ya da bağlantı koptu; işlem sağlayıcıda ONAYLANMIŞ olabilir.
                // Simülatör bilerek "onaylandı" der: tehlikeli senaryo budur, test edilmesi gereken de bu.
                SimulatedBehavior.Timeout => PaymentOutcome.Approved,
                SimulatedBehavior.LateSuccess => PaymentOutcome.Approved,
                SimulatedBehavior.ConnectionLost => PaymentOutcome.Approved,
                _ => PaymentOutcome.Approved
            };
        }
    }
}
