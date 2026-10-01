using Restaurant.Devices.Packaging;

namespace Restaurant.BranchBox.UpdateAgent;

/// <summary>
/// bkz. REST-331 Faz 3 - agent'ın yolları. Bütün yollar kurulum kökünden türetilir; istek
/// dosyasından hiçbir YOL okunmaz (istek kutunun yazabildiği yerdedir).
/// </summary>
public sealed class UpdateAgentOptions
{
    public UpdateAgentOptions(string rootPath)
    {
        RootPath = Path.GetFullPath(rootPath);
    }

    public string RootPath { get; }

    public string ServiceName { get; init; } = "Restaurant BranchBox";

    public Uri HealthUri { get; init; } = new("https://127.0.0.1:8443/health");

    public TimeSpan PollInterval { get; init; } = TimeSpan.FromMinutes(1);

    /// <summary>Updater'ın tek çalıştırmadaki üst süresi (yedek + migration dâhil).</summary>
    public TimeSpan UpdaterTimeout { get; init; } = TimeSpan.FromHours(2);

    /// <summary>Kutunun yazabildiği rollout dizini (<c>data/rollout</c>): istek ve indirilen paket.</summary>
    public string RolloutDirectory => Path.Combine(RootPath, "data", "rollout");

    public string RequestPath => Path.Combine(RolloutDirectory, UpdateAgentFiles.RequestFileName);

    /// <summary>
    /// Agent'ın sonucu yazdığı dosya; kutu okuyup buluta bildirir. Kutunun yazabildiği dizinde:
    /// kutu buna yalnız KENDİ raporunu uydurabilir, kuruluma etkisi yoktur.
    /// </summary>
    public string StatusPath => Path.Combine(RolloutDirectory, UpdateAgentFiles.StatusFileName);

    public string BoxPackagesDirectory => Path.Combine(RolloutDirectory, UpdateAgentFiles.PackagesDirectoryName);

    /// <summary>
    /// Agent'ın KENDİ dizini (<c>state/</c> altında; LocalService yalnız okuyabilir). Paket buraya
    /// kopyalanıp o kopya doğrulanır ve kurulur: doğrulamadan sonra kutunun dosyayı değiştirmesi
    /// (TOCTOU) böylece imkânsızdır.
    /// </summary>
    public string AgentDirectory => Path.Combine(RootPath, "state", "update-agent");

    public string AgentPackagesDirectory => Path.Combine(AgentDirectory, "packages");

    public string JournalPath => Path.Combine(AgentDirectory, "update-agent.json");

    /// <summary>Güvenilir doğrulama anahtarları; updater'la aynı, yönetici sahipli dizin.</summary>
    public string SigningKeysPath => Path.Combine(RootPath, "config", "update-keys");

    public string ActiveReleasePath => Path.Combine(RootPath, "active-release.json");

    public string UpdaterPath => Path.Combine(RootPath, "tools", "updater", "Restaurant.BranchBox.Updater.exe");
}
