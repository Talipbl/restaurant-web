namespace Restaurant.BranchBox.Updater.Infrastructure;

public sealed class WindowsServiceController : IBranchBoxServiceController
{
    private readonly string _serviceName;
    private readonly TimeSpan _timeout;

    public WindowsServiceController(string serviceName, TimeSpan timeout)
    {
        _serviceName = serviceName;
        _timeout = timeout;
    }

    public async Task StopAsync(CancellationToken cancellationToken = default)
    {
        EnsureWindows();
        var state = await QueryStateAsync(cancellationToken);
        if (state == ServiceState.Stopped)
        {
            return;
        }

        await RunScAsync(["stop", _serviceName], cancellationToken, acceptAlreadyTransitioning: true);
        await WaitForStateAsync(ServiceState.Stopped, cancellationToken);
    }

    public async Task StartAsync(CancellationToken cancellationToken = default)
    {
        EnsureWindows();
        var state = await QueryStateAsync(cancellationToken);
        if (state == ServiceState.Running)
        {
            return;
        }

        await RunScAsync(["start", _serviceName], cancellationToken, acceptAlreadyTransitioning: true);
        await WaitForStateAsync(ServiceState.Running, cancellationToken);
    }

    private async Task WaitForStateAsync(ServiceState expected, CancellationToken cancellationToken)
    {
        var deadline = DateTimeOffset.UtcNow + _timeout;
        while (DateTimeOffset.UtcNow < deadline)
        {
            if (await QueryStateAsync(cancellationToken) == expected)
            {
                return;
            }

            await Task.Delay(TimeSpan.FromSeconds(1), cancellationToken);
        }

        throw new TimeoutException($"{_serviceName} servisi {expected} durumuna geçmedi.");
    }

    private async Task<ServiceState> QueryStateAsync(CancellationToken cancellationToken)
    {
        var output = await RunScAsync(["query", _serviceName], cancellationToken);
        if (output.Contains("STATE", StringComparison.OrdinalIgnoreCase) &&
            output.Contains("RUNNING", StringComparison.OrdinalIgnoreCase))
        {
            return ServiceState.Running;
        }

        if (output.Contains("STATE", StringComparison.OrdinalIgnoreCase) &&
            output.Contains("STOPPED", StringComparison.OrdinalIgnoreCase))
        {
            return ServiceState.Stopped;
        }

        return ServiceState.Transitioning;
    }

    private async Task<string> RunScAsync(
        IReadOnlyList<string> arguments,
        CancellationToken cancellationToken,
        bool acceptAlreadyTransitioning = false)
    {
        try
        {
            return await ProcessRunner.RunAsync(
                "sc.exe",
                arguments,
                workingDirectory: null,
                environment: null,
                _timeout,
                cancellationToken);
        }
        catch (InvalidOperationException exception) when (
            acceptAlreadyTransitioning &&
            (exception.Message.Contains("1056", StringComparison.Ordinal) ||
             exception.Message.Contains("1062", StringComparison.Ordinal)))
        {
            return exception.Message;
        }
    }

    private static void EnsureWindows()
    {
        if (!OperatingSystem.IsWindows())
        {
            throw new PlatformNotSupportedException("BranchBox servis yönetimi yalnız Windows'ta çalışır.");
        }
    }

    private enum ServiceState
    {
        Stopped,
        Running,
        Transitioning
    }
}
