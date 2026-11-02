using System.Runtime.InteropServices;
using System.Text.Json;
using Restaurant.BranchBox.Updater.Infrastructure;
using Restaurant.BranchBox.Updater.Packages;
using Restaurant.Devices.Packaging;

namespace Restaurant.BranchBox.Updater;

public static class Program
{
    public static async Task<int> Main(string[] args)
    {
        try
        {
            if (args.Length == 0)
            {
                PrintUsage();
                return 2;
            }

            var command = args[0].ToLowerInvariant();
            var values = ParseArguments(args.Skip(1).ToArray());
            switch (command)
            {
                case "create-package":
                    await BranchBoxPackageBuilder.CreateAsync(
                        Required(values, "payload"),
                        Required(values, "manifest"),
                        Required(values, "private-key"),
                        Required(values, "output"));
                    Console.WriteLine($"Paket oluşturuldu: {Path.GetFullPath(Required(values, "output"))}");
                    return 0;

                case "verify":
                    var verified = await new BranchBoxPackageVerifier(
                            new DirectorySigningKeyStore(Required(values, "keys")))
                        .VerifyAsync(Required(values, "package"));
                    Console.WriteLine(
                        $"Paket doğrulandı: {verified.Manifest.PackageId} {verified.Manifest.Version} " +
                        $"({verified.Manifest.SigningKeyId})");
                    return 0;

                case "apply":
                    return await ApplyAsync(values);

                case "rollback":
                    return await RollbackAsync(values);

                case "provision-database":
                    return await ProvisionDatabaseAsync(values);

                default:
                    throw new ArgumentException($"Bilinmeyen komut: {command}.");
            }
        }
        catch (Exception exception)
        {
            Console.Error.WriteLine(exception.Message);
            return 1;
        }
    }

    private static async Task<int> ApplyAsync(IReadOnlyDictionary<string, string> values)
    {
        var options = await CreateOptionsAsync(values);
        options.Validate();
        await using var updateLock = AcquireUpdateLock(options.RootPath);

        var verifier = new BranchBoxPackageVerifier(new DirectorySigningKeyStore(options.SigningKeysPath));
        var stager = new ReleaseStager(options.ReleasesPath);
        var journal = new FileUpdateJournal(options.StatePath);
        var service = new WindowsServiceController(options.ServiceName, options.OperationTimeout);
        var database = new SqlServerBranchBoxDatabaseUpdater(options.ConnectionString);
        var migrator = new ProcessMigrationRunner(options.RootPath, options.ConfigPath, options.MigrationTimeout);
        var activeRelease = new ActiveReleaseStore(options.ActiveReleasePath);
        using var health = new HttpBranchBoxHealthProbe(options.HealthUri, options.HealthTimeout);
        var maintenanceGuard = new FileUpdateMaintenanceGuard(options.MaintenancePath);
        var phaseObserver = CreatePhaseObserver(values, options);

        var coordinator = new BranchBoxUpdateCoordinator(
            options,
            verifier,
            stager,
            journal,
            service,
            database,
            migrator,
            activeRelease,
            health,
            maintenanceGuard,
            phaseObserver);
        try
        {
            var state = await coordinator.ApplyAsync(Required(values, "package"));
            Console.WriteLine($"Güncelleme tamamlandı: {state.TargetVersion} ({state.Phase}).");
            ImportTrustedKeys(state, options.SigningKeysPath);
            return UpdaterExitCodes.Success;
        }
        catch (BranchBoxNotQuiescentException exception)
        {
            // Erteleme, arıza değil. Kontrol servis durdurulduktan sonra
            // tutmadıysa coordinator eski sürümü zaten geri açtı; o dönüş de arıza sayılmaz.
            Console.Error.WriteLine(exception.Message);
            return UpdaterExitCodes.Deferred;
        }
        catch (Exception exception) when (exception is not AggregateException)
        {
            // Coordinator hatayı yeniden fırlatır; eski sürüme güvenle dönüldüyse journal
            // RolledBack der. Dönüş de başarısızsa AggregateException gelir ve 1 döner.
            Console.Error.WriteLine(exception.Message);
            var state = await journal.LoadAsync();
            return state?.Phase == UpdatePhase.RolledBack
                ? UpdaterExitCodes.RolledBack
                : UpdaterExitCodes.Failed;
        }
    }

    /// <summary>
    /// Yalnız sağlıklı güncellemeden sonra. Kopya hatası güncellemeyi geri almaz: sürüm çalışıyor,
    /// bir sonraki sağlıklı güncelleme yeniden dener.
    /// </summary>
    private static void ImportTrustedKeys(BranchBoxUpdateState state, string signingKeysPath)
    {
        try
        {
            foreach (var keyId in TrustedKeyImporter.ImportAfterUpdate(state, signingKeysPath))
            {
                Console.WriteLine($"Güvenilen anahtar eklendi: {keyId}");
            }
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            Console.Error.WriteLine($"Güvenilen anahtarlar eklenemedi: {exception.Message}");
        }
    }

    private static async Task<int> RollbackAsync(IReadOnlyDictionary<string, string> values)
    {
        var options = await CreateOptionsAsync(values);
        options.Validate(requireSigningKeys: false);
        await using var updateLock = AcquireUpdateLock(options.RootPath);
        using var health = new HttpBranchBoxHealthProbe(options.HealthUri, options.HealthTimeout);

        var coordinator = new BranchBoxUpdateCoordinator(
            options,
            new BranchBoxPackageVerifier(new DirectorySigningKeyStore(options.SigningKeysPath)),
            new ReleaseStager(options.ReleasesPath),
            new FileUpdateJournal(options.StatePath),
            new WindowsServiceController(options.ServiceName, options.OperationTimeout),
            new SqlServerBranchBoxDatabaseUpdater(options.ConnectionString),
            new ProcessMigrationRunner(options.RootPath, options.ConfigPath, options.MigrationTimeout),
            new ActiveReleaseStore(options.ActiveReleasePath),
            health,
            new FileUpdateMaintenanceGuard(options.MaintenancePath));

        var state = await coordinator.RollbackAsync();
        Console.WriteLine(
            $"Rollback tamamlandı: {state.TargetVersion} → {state.PreviousVersion} ({state.Phase}).");
        return 0;
    }

    /// <summary>
    /// Kurulum betiğinin ilk <c>apply</c>'dan ÖNCE çağırdığı SQL hazırlığı: veritabanı, servis hesaplarının
    /// login'leri ve yedek dizini izni. Sırası önemlidir: apply servisi başlatıp health bekler ve servis
    /// hesabının login'i yoksa ilk kurulum geri alınır.
    /// </summary>
    private static async Task<int> ProvisionDatabaseAsync(IReadOnlyDictionary<string, string> values)
    {
        if (!OperatingSystem.IsWindows())
        {
            throw new PlatformNotSupportedException("provision-database yalnız Windows kutusunda çalışır.");
        }

        var options = await CreateOptionsAsync(values);
        options.Validate(requireSigningKeys: false);

        var provisioner = new SqlServerBranchBoxDatabaseProvisioner(options.ConnectionString);
        await provisioner.ProvisionAsync(Console.Out);
        await provisioner.GrantBackupDirectoryAccessAsync(options.BackupsPath, Console.Out);
        return 0;
    }

    private static async Task<BranchBoxUpdateOptions> CreateOptionsAsync(
        IReadOnlyDictionary<string, string> values)
    {
        var rootPath = Path.GetFullPath(Required(values, "root"));
        var configPath = Path.Combine(rootPath, "config", "appsettings.json");
        return new BranchBoxUpdateOptions
        {
            RootPath = rootPath,
            SigningKeysPath = values.GetValueOrDefault(
                "keys",
                Path.Combine(rootPath, "config", "update-keys")),
            ConnectionString = await ReadConnectionStringAsync(configPath),
            HealthUri = new Uri(values.GetValueOrDefault("health-url", "https://127.0.0.1:8443/health")),
            ServiceName = values.GetValueOrDefault("service-name", "Restaurant BranchBox"),
            RuntimeIdentifier = values.GetValueOrDefault("runtime", RuntimeInformation.RuntimeIdentifier)
        };
    }

    private static IUpdatePhaseObserver CreatePhaseObserver(
        IReadOnlyDictionary<string, string> values,
        BranchBoxUpdateOptions options)
    {
        if (!values.TryGetValue("pause-after-phase", out var value))
        {
            return NoOpUpdatePhaseObserver.Instance;
        }

        if (!Enum.TryParse<UpdatePhase>(value, ignoreCase: true, out var phase))
        {
            throw new ArgumentException($"Geçersiz update fazı: {value}.");
        }

        return new FileUpdatePhasePause(phase, Path.GetDirectoryName(options.StatePath)!);
    }

    private static FileStream AcquireUpdateLock(string rootPath)
    {
        var lockPath = Path.Combine(rootPath, "state", "update.lock");
        try
        {
            return new FileStream(
                lockPath,
                FileMode.OpenOrCreate,
                FileAccess.ReadWrite,
                FileShare.None,
                1,
                FileOptions.WriteThrough);
        }
        catch (IOException exception)
        {
            throw new InvalidOperationException("Başka bir BranchBox güncellemesi çalışıyor.", exception);
        }
    }

    private static async Task<string> ReadConnectionStringAsync(string configPath)
    {
        await using var stream = File.OpenRead(configPath);
        using var document = await JsonDocument.ParseAsync(stream);
        if (!document.RootElement.TryGetProperty("ConnectionStrings", out var connectionStrings) ||
            !connectionStrings.TryGetProperty("Default", out var defaultConnection) ||
            string.IsNullOrWhiteSpace(defaultConnection.GetString()))
        {
            throw new InvalidDataException(
                $"ConnectionStrings:Default kalıcı yapılandırmada bulunamadı: {configPath}.");
        }

        return defaultConnection.GetString()!;
    }

    private static Dictionary<string, string> ParseArguments(string[] args)
    {
        var values = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        for (var index = 0; index < args.Length; index += 2)
        {
            if (!args[index].StartsWith("--", StringComparison.Ordinal) || index + 1 >= args.Length)
            {
                throw new ArgumentException($"Geçersiz argüman: {args[index]}.");
            }

            values.Add(args[index][2..], args[index + 1]);
        }

        return values;
    }

    private static string Required(IReadOnlyDictionary<string, string> values, string name)
    {
        if (!values.TryGetValue(name, out var value) || string.IsNullOrWhiteSpace(value))
        {
            throw new ArgumentException($"--{name} zorunludur.");
        }

        return value;
    }

    private static void PrintUsage()
    {
        Console.Error.WriteLine("""
            Kullanım:
              create-package --payload <dizin> --manifest <json> --private-key <pem> --output <zip>
              verify --package <zip> --keys <anahtar-dizini>
              apply --package <zip> --root <kurulum-kökü> [--keys <anahtar-dizini>] [--health-url <url>] [--pause-after-phase <faz>]
              rollback --root <kurulum-kökü> [--health-url <url>]
              provision-database --root <kurulum-kökü>

            Anahtar dizini manifestteki signingKeyId ile eşleşen <keyId>.pem dosyalarını içerir.
            """);
    }
}
