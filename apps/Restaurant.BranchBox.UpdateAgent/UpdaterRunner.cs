using System.Diagnostics;

namespace Restaurant.BranchBox.UpdateAgent;

public interface IUpdaterRunner
{
    /// <summary>Updater'ın <c>apply</c> komutunu çalıştırır ve çıkış kodunu döner; zaman aşımında <c>null</c>.</summary>
    Task<int?> ApplyAsync(string packagePath, CancellationToken cancellationToken);
}

/// <summary>
/// bkz. REST-331 Faz 3 - updater'ı ayrı süreç olarak çalıştırır. Updater kendi kilidini, imza
/// doğrulamasını, yedeğini ve geri dönüşünü zaten yapıyor; agent onun yerine geçmez, onu
/// güvenli koşullarda tetikler.
/// </summary>
public sealed class ProcessUpdaterRunner : IUpdaterRunner
{
    private readonly UpdateAgentOptions _options;
    private readonly ILogger<ProcessUpdaterRunner> _logger;

    public ProcessUpdaterRunner(UpdateAgentOptions options, ILogger<ProcessUpdaterRunner> logger)
    {
        _options = options;
        _logger = logger;
    }

    public async Task<int?> ApplyAsync(string packagePath, CancellationToken cancellationToken)
    {
        var startInfo = new ProcessStartInfo(_options.UpdaterPath)
        {
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            CreateNoWindow = true
        };

        // Argümanlar liste olarak verilir; yol boşluk içerse de kabuk yorumlamasına girmez.
        foreach (var argument in new[]
                 {
                     "apply",
                     "--package", packagePath,
                     "--root", _options.RootPath,
                     "--health-url", _options.HealthUri.AbsoluteUri,
                     "--service-name", _options.ServiceName
                 })
        {
            startInfo.ArgumentList.Add(argument);
        }

        using var process = Process.Start(startInfo)
                            ?? throw new InvalidOperationException("Updater başlatılamadı.");

        var output = process.StandardOutput.ReadToEndAsync(cancellationToken);
        var error = process.StandardError.ReadToEndAsync(cancellationToken);

        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(_options.UpdaterTimeout);

        try
        {
            await process.WaitForExitAsync(timeout.Token);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            // Updater'ı yarıda öldürmek son çare: journal'ı kaldığı fazdan devam ettirilebilir,
            // bakım işareti eski binary'nin yeni şemayla açılmasını engeller (bkz. ADR.md).
            _logger.LogError("Updater {Timeout} içinde bitmedi; sonlandırılıyor.", _options.UpdaterTimeout);
            process.Kill(entireProcessTree: true);
            return null;
        }

        _logger.LogInformation("Updater çıktı ({ExitCode}): {Output} {Error}",
            process.ExitCode, (await output).Trim(), (await error).Trim());

        return process.ExitCode;
    }
}
