using Restaurant.Devices.Enums;
using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Options;
using Volo.Abp.DependencyInjection;

namespace Restaurant.Devices.Adapters.Simulation
{
    /// <summary>
    /// Yazıcı simülatörü. Bastığı belgeleri bellekte tutar; testler "ne basıldı"yı byte dizisi
    /// üzerinden değil, anlamlı belge üzerinden doğrular — "akıllı sunucu, aptal adaptör"
    /// ilkesinin test edilebilirlik getirisi tam olarak budur.
    /// </summary>
    /// <remarks>
    /// Singleton'dır: bir adaptör örneği bir FİZİKSEL cihazı temsil eder. Transient olsaydı
    /// "ne basıldı" birikimi her çözümlemede sıfırlanır ve simülatörün tek varlık sebebi olan
    /// çift baskı senaryosu doğrulanamaz hâle gelirdi (bkz. REST-310).
    /// </remarks>
    [ExposeServices(typeof(IDeviceAdapter), typeof(IPrinterAdapter))]
    public class SimulatedPrinterAdapter : IPrinterAdapter, ISingletonDependency
    {
        private readonly SimulatedDeviceRunner _runner;
        private readonly List<PrintDocument> _printed = new();

        public SimulatedPrinterAdapter(IOptions<SimulatedDeviceOptions> options)
            : this(new SimulatedDeviceRunner(options.Value))
        {
        }

        public SimulatedPrinterAdapter(SimulatedDeviceRunner runner)
        {
            _runner = runner;
        }

        public DeviceKind Kind => DeviceKind.Printer;

        public string DriverKey => "simulator";

        /// <summary>Testlerin doğrulaması için basılan belgeler. Gerçek adaptörde karşılığı yoktur.</summary>
        public IReadOnlyList<PrintDocument> PrintedDocuments => _printed;

        public Task<DeviceHealth> ProbeAsync(CancellationToken cancellationToken = default)
            => Task.FromResult(_runner.Probe());

        public async Task<DeviceCommandResult> PrintAsync(PrintDocument document, CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(document);

            var result = await _runner.RunAsync(cancellationToken);

            // Geç başarı senaryosunda çağıran timeout görür AMA fiş fiilen çıkmıştır; simülatörün
            // bunu kaydetmesi şart, yoksa "timeout aldık, tekrar basalım" davranışının çift fiş
            // ürettiği testlerde gösterilemez.
            if (result.IsSuccess || _runner.Options.Behavior == SimulatedBehavior.LateSuccess)
            {
                _printed.Add(document);
            }

            return result;
        }
    }
}
