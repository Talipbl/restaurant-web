using System.IO.Pipes;
using System.Reflection;
using System.Runtime.Versioning;
using Microsoft.Extensions.Hosting.WindowsServices;
using Microsoft.Extensions.Options;
using Restaurant.BranchBox.Cloud;
using Restaurant.BranchBox.Security;
using Restaurant.BranchBox.Security.Certificates;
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

        // bkz. REST-307 - LAN sertifikası. Kestrel'e sabit bir sertifika VERİLMEZ; her TLS el
        // sıkışmasında dosyaya bakan bir seçici verilir. Sertifika bulutta yenilenip kutuya dosya
        // olarak indiği için, sabit sertifika yenilemenin ancak servis yeniden başlatılınca
        // etkili olması demekti — şube gece yarısı yeniden başlatılmaz.
        var certificateProvider = ConfigureLanCertificate(builder);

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
        var schemaMigrator = app.Services.GetRequiredService<IDatabaseSchemaMigrator>();

        if (HasArgument(args, "--migrate-database"))
        {
            var expectedSchema = GetArgumentValue(args, "--expected-schema");
            await schemaMigrator.MigrateAsync(expectedSchema);
            await app.DisposeAsync();
            return 0;
        }

        // İlk kurulumda hiç sertifika yoksa geçici çift üretilir; yoksa updater'ın TLS üzerinden
        // okuduğu health hiç geçmez ve kurulum geri alınır. Migration modunda yapılmaz: o süreç
        // updater'ın (yönetici) hesabıyla koşar ve kutunun sertifika kararını vermemeli.
        try
        {
            certificateProvider.EnsureBootstrapCertificate(DateTime.UtcNow);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException
                                              or System.Security.Cryptography.CryptographicException)
        {
            app.Logger.LogError(exception, "Geçici LAN sertifikası üretilemedi.");
        }

        // ABP initialization background worker'ları başlatabilir. Şema kontrolü bundan önce
        // yapılmazsa ilk kurulumda worker'lar henüz oluşmamış tablolara erişebilir.
        await schemaMigrator.EnsureReadyForStartupAsync();
        await app.InitializeApplicationAsync();
        var runtimeVersion = typeof(Program).Assembly
            .GetCustomAttribute<AssemblyInformationalVersionAttribute>()?
            .InformationalVersion ?? "unknown";
        app.Logger.LogInformation("Restaurant BranchBox sürümü başlatıldı: {Version}", runtimeVersion);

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

    /// <summary>
    /// bkz. REST-307 - sertifika seçicisini Kestrel'e bağlar ve sağlayıcıyı konteynere verir.
    ///
    /// Sertifika yoksa süreç yine de ayağa kalkar; seçici <c>null</c> döner ve TLS el sıkışması
    /// başarısız olur. Açılışta patlamak kilitlenme üretirdi: sertifikayı indirecek olan senkron,
    /// ancak kutu çalışıyorken çalışır. Bu hâl <c>/health</c>'te görünür.
    /// </summary>
    private static BranchBoxCertificateProvider ConfigureLanCertificate(WebApplicationBuilder builder)
    {
        var options = new BranchBoxOptions();
        builder.Configuration.GetSection(BranchBoxOptions.SectionName).Bind(options);

        var cloudOptions = new BranchBoxCloudAgentOptions();
        builder.Configuration.GetSection(BranchBoxCloudAgentOptions.SectionName).Bind(cloudOptions);

        var loggerFactory = LoggerFactory
            .Create(logging => logging.AddConfiguration(builder.Configuration.GetSection("Logging")).AddConsole());

        // bkz. REST-331 Faz 4 - yönetilen sertifika önce sunulur; elle kurulmuş yol yedektir.
        var managedStore = new BranchBoxLanCertificateStore(
            BranchBoxLanCertificateStore.PathFor(new BranchBoxPaths(Options.Create(cloudOptions))),
            loggerFactory.CreateLogger<BranchBoxLanCertificateStore>());

        var provider = new BranchBoxCertificateProvider(
            options,
            loggerFactory.CreateLogger<BranchBoxCertificateProvider>(),
            managedStore);

        builder.Services.AddSingleton(managedStore);
        builder.Services.AddSingleton(provider);

        builder.WebHost.ConfigureKestrel(kestrel =>
        {
            kestrel.ConfigureHttpsDefaults(https =>
            {
                https.ServerCertificateSelector = (_, _) => provider.SelectCertificate();
            });
        });

        return provider;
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
