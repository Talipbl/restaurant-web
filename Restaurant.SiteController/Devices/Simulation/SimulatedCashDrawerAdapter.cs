using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Options;
using Volo.Abp.DependencyInjection;

namespace Restaurant.SiteController.Devices.Simulation
{
    /// <summary>Para çekmecesi simülatörü. Kaç kez açıldığını sayar; denetim kaydı testleri bunu kullanır.</summary>
    public class SimulatedCashDrawerAdapter : ICashDrawerAdapter, ITransientDependency
    {
        private readonly SimulatedDeviceRunner _runner;

        public SimulatedCashDrawerAdapter(IOptions<SimulatedDeviceOptions> options)
            : this(new SimulatedDeviceRunner(options.Value))
        {
        }

        public SimulatedCashDrawerAdapter(SimulatedDeviceRunner runner)
        {
            _runner = runner;
        }

        public DeviceKind Kind => DeviceKind.CashDrawer;

        public string DriverKey => "simulator";

        public int OpenCount { get; private set; }

        public Task<DeviceHealth> ProbeAsync(CancellationToken cancellationToken = default)
            => Task.FromResult(_runner.Probe());

        public async Task<DeviceCommandResult> OpenAsync(CancellationToken cancellationToken = default)
        {
            var result = await _runner.RunAsync(cancellationToken);

            if (result.IsSuccess || _runner.Options.Behavior == SimulatedBehavior.LateSuccess)
            {
                OpenCount++;
            }

            return result;
        }
    }
}
