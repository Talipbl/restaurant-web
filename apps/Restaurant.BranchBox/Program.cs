using System.IO.Pipes;
using System.Reflection;
using System.Runtime.Versioning;
using Microsoft.Extensions.Hosting.WindowsServices;
using Restaurant.Persistence.Data;
using Volo.Abp.Autofac;

namespace Restaurant.BranchBox;

public class Program
{
    public static async Task<int> Main(string[] args)
    {
        var builder = WebApplication.CreateBuilder(args);

        var externalConfigPath = Environment.GetEnvironmentVariable("RESTAURANT_BRANCHBOX_CONFIG");
        if (!string.IsNullOrWhiteSpace(externalConfigPath))
        {
            builder.Configuration.AddJsonFile(
                Path.GetFullPath(externalConfigPath),
                optional: false,
                reloadOnChange: true);
        }

        // Kutu, oturum açmış bir kullanıcı olmadan çalışmak zorundadır: şube bilgisayarı açıldığında
        // kimse giriş yapmasa bile mutfak yazıcısı ve API ayakta olmalı. Windows servisi olarak
        // koşmak bunun karşılığıdır; konsoldan çalıştırıldığında bu çağrı etkisizdir.
        builder.Host.UseWindowsService(options => options.ServiceName = "Restaurant BranchBox");
        builder.Host.UseAutofac();

        if (OperatingSystem.IsWindows() && WindowsServiceHelpers.IsWindowsService())
        {
            AddWindowsEventLog(builder);
        }

        await builder.AddApplicationAsync<BranchBoxModule>();

        var app = builder.Build();
        await app.InitializeApplicationAsync();
        var runtimeVersion = typeof(Program).Assembly
            .GetCustomAttribute<AssemblyInformationalVersionAttribute>()?
            .InformationalVersion ?? "unknown";
        app.Logger.LogInformation("Restaurant BranchBox sürümü başlatıldı: {Version}", runtimeVersion);

        if (HasArgument(args, "--migrate-database"))
        {
            var expectedSchema = GetArgumentValue(args, "--expected-schema");
            await app.Services
                .GetRequiredService<IDatabaseSchemaMigrator>()
                .MigrateAsync(expectedSchema);
            await app.DisposeAsync();
            return 0;
        }

        var shutdownPipeName = Environment.GetEnvironmentVariable("RESTAURANT_BRANCHBOX_SHUTDOWN_PIPE");
        if (string.IsNullOrWhiteSpace(shutdownPipeName))
        {
            await app.RunAsync();
        }
        else
        {
            using var shutdown = new CancellationTokenSource();
            var pipeTask = WaitForShutdownSignalAsync(shutdownPipeName, shutdown);
            try
            {
                await app.RunAsync(shutdown.Token);
            }
            finally
            {
                await shutdown.CancelAsync();
            }

            try
            {
                await pipeTask;
            }
            catch (OperationCanceledException) when (shutdown.IsCancellationRequested)
            {
                // Host pipe sinyali dışında kapandıysa bekleyen pipe listener da sonlandırılır.
            }
        }

        return 0;
    }

    private static bool HasArgument(string[] args, string name)
    {
        return args.Any(argument => string.Equals(argument, name, StringComparison.OrdinalIgnoreCase));
    }

    private static string? GetArgumentValue(string[] args, string name)
    {
        for (var index = 0; index < args.Length - 1; index++)
        {
            if (string.Equals(args[index], name, StringComparison.OrdinalIgnoreCase))
            {
                return args[index + 1];
            }
        }

        return null;
    }

    private static async Task WaitForShutdownSignalAsync(
        string pipeName,
        CancellationTokenSource shutdown)
    {
        await using var pipe = new NamedPipeServerStream(
            pipeName,
            PipeDirection.In,
            maxNumberOfServerInstances: 1,
            PipeTransmissionMode.Byte,
            PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
        await pipe.WaitForConnectionAsync(shutdown.Token);
        var buffer = new byte[1];
        await pipe.ReadExactlyAsync(buffer, shutdown.Token);
        await shutdown.CancelAsync();
    }

    [SupportedOSPlatform("windows")]
    private static void AddWindowsEventLog(WebApplicationBuilder builder)
    {
        builder.Logging.AddEventLog(settings => settings.SourceName = "Restaurant BranchBox");
    }
}
