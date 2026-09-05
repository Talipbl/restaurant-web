using System.Runtime.InteropServices;
using System.Text.Json;
using Restaurant.BranchBox.Updater.Infrastructure;
using Restaurant.BranchBox.Updater.Packages;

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
        var rootPath = Path.GetFullPath(Required(values, "root"));
        var configPath = Path.Combine(rootPath, "config", "appsettings.json");
        var options = new BranchBoxUpdateOptions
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
        options.Validate();
        await using var updateLock = AcquireUpdateLock(rootPath);

        var verifier = new BranchBoxPackageVerifier(new DirectorySigningKeyStore(options.SigningKeysPath));
        var stager = new ReleaseStager(options.ReleasesPath);
        var journal = new FileUpdateJournal(options.StatePath);
        var service = new WindowsServiceController(options.ServiceName, options.OperationTimeout);
        var database = new SqlServerBranchBoxDatabaseUpdater(options.ConnectionString);
        var migrator = new ProcessMigrationRunner(options.ConfigPath, options.OperationTimeout);
        var activeRelease = new ActiveReleaseStore(options.ActiveReleasePath);
        using var health = new HttpBranchBoxHealthProbe(options.HealthUri, options.OperationTimeout);

        var coordinator = new BranchBoxUpdateCoordinator(
            options,
            verifier,
            stager,
            journal,
            service,
            database,
            migrator,
            activeRelease,
            health);
        var state = await coordinator.ApplyAsync(Required(values, "package"));
        Console.WriteLine($"Güncelleme tamamlandı: {state.TargetVersion} ({state.Phase}).");
        return 0;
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
              apply --package <zip> --root <kurulum-kökü> [--keys <anahtar-dizini>] [--health-url <url>]

            Anahtar dizini manifestteki signingKeyId ile eşleşen <keyId>.pem dosyalarını içerir.
            """);
    }
}
