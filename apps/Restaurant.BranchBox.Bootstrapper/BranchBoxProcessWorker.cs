using System.Diagnostics;
using System.IO.Pipes;
using System.Text.Json;

namespace Restaurant.BranchBox.Bootstrapper;

public sealed class BranchBoxProcessWorker : BackgroundService
{
    private readonly BootstrapperOptions _options;
    private readonly BranchBoxStartupGuard _startupGuard;
    private readonly ILogger<BranchBoxProcessWorker> _logger;
    private Process? _child;
    private volatile bool _stopping;

    public BranchBoxProcessWorker(
        BootstrapperOptions options,
        BranchBoxStartupGuard startupGuard,
        ILogger<BranchBoxProcessWorker> logger)
    {
        _options = options;
        _startupGuard = startupGuard;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var maintenanceReported = false;
        while (!stoppingToken.IsCancellationRequested)
        {
            if (_startupGuard.IsBlocked)
            {
                if (!maintenanceReported)
                {
                    _logger.LogWarning(
                        "BranchBox kalıcı güncelleme bakım kilidi nedeniyle başlatılmadı: {MaintenancePath}",
                        _options.MaintenancePath);
                    maintenanceReported = true;
                }

                await Task.Delay(TimeSpan.FromSeconds(5), stoppingToken);
                continue;
            }

            maintenanceReported = false;
            var releasePath = await ResolveActiveReleasePathAsync(stoppingToken);
            var executable = Path.Combine(releasePath, "Restaurant.BranchBox.exe");
            if (!File.Exists(executable))
            {
                throw new FileNotFoundException("Aktif BranchBox executable bulunamadı.", executable);
            }

            var startInfo = new ProcessStartInfo(executable)
            {
                UseShellExecute = false,
                WorkingDirectory = releasePath,
                CreateNoWindow = true
            };
            startInfo.Environment["RESTAURANT_BRANCHBOX_CONFIG"] = _options.ConfigPath;
            startInfo.Environment["RESTAURANT_BRANCHBOX_SHUTDOWN_PIPE"] = _options.ShutdownPipeName;
            startInfo.Environment["RESTAURANT_BRANCHBOX_ROOT"] = _options.RootPath;

            _child = Process.Start(startInfo)
                ?? throw new InvalidOperationException("BranchBox child process başlatılamadı.");
            _logger.LogInformation("BranchBox release başlatıldı: {ReleasePath}", releasePath);

            try
            {
                await _child.WaitForExitAsync(stoppingToken);
                if (_stopping)
                {
                    break;
                }

                _logger.LogError(
                    "BranchBox beklenmedik biçimde sonlandı. ExitCode={ExitCode}; yeniden başlatılacak.",
                    _child.ExitCode);
                await Task.Delay(TimeSpan.FromSeconds(5), stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            finally
            {
                _child.Dispose();
                _child = null;
            }
        }
    }

    public override async Task StopAsync(CancellationToken cancellationToken)
    {
        _stopping = true;
        var child = _child;
        if (child is not null && !child.HasExited)
        {
            try
            {
                await using var pipe = new NamedPipeClientStream(
                    ".",
                    _options.ShutdownPipeName,
                    PipeDirection.Out,
                    PipeOptions.Asynchronous);
                using var connectTimeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
                connectTimeout.CancelAfter(TimeSpan.FromSeconds(5));
                await pipe.ConnectAsync(connectTimeout.Token);
                await pipe.WriteAsync(new byte[] { 1 }, cancellationToken);
                await pipe.FlushAsync(cancellationToken);

                using var exitTimeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
                exitTimeout.CancelAfter(_options.GracefulShutdownTimeout);
                await child.WaitForExitAsync(exitTimeout.Token);
            }
            catch (Exception exception) when (exception is IOException or OperationCanceledException)
            {
                _logger.LogWarning(exception, "BranchBox zarif kapanmadı; process ağacı sonlandırılıyor.");
                child.Kill(entireProcessTree: true);
            }
        }

        await base.StopAsync(cancellationToken);
    }

    private async Task<string> ResolveActiveReleasePathAsync(CancellationToken cancellationToken)
    {
        await using var stream = File.OpenRead(_options.ActiveReleasePath);
        using var document = await JsonDocument.ParseAsync(stream, cancellationToken: cancellationToken);
        var root = document.RootElement;
        var version = root.TryGetProperty("version", out var camelCaseVersion)
            ? camelCaseVersion.GetString()
            : root.GetProperty("Version").GetString();
        if (string.IsNullOrWhiteSpace(version) || version.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0)
        {
            throw new InvalidDataException("active-release.json geçerli bir version içermiyor.");
        }

        var releasesRoot = Path.TrimEndingDirectorySeparator(Path.GetFullPath(_options.ReleasesPath)) +
                           Path.DirectorySeparatorChar;
        var releasePath = Path.GetFullPath(Path.Combine(releasesRoot, version));
        if (!releasePath.StartsWith(releasesRoot, StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidDataException("Aktif release yolu releases kökünün dışında.");
        }

        return releasePath;
    }
}
