using Microsoft.Extensions.Options;

namespace Restaurant.BranchBox.Cloud;

public sealed class BranchBoxPaths
{
    public BranchBoxPaths(IOptions<BranchBoxCloudAgentOptions> options)
        : this(options, Environment.GetEnvironmentVariable("RESTAURANT_BRANCHBOX_ROOT"))
    {
    }

    /// <summary>
    /// Kurulum kökünü ortam değişkeni yerine doğrudan alır; testler süreç genelindeki
    /// <c>RESTAURANT_BRANCHBOX_ROOT</c>'a dokunmadan kurulum yerleşimini kurabilsin diye.
    /// </summary>
    public BranchBoxPaths(IOptions<BranchBoxCloudAgentOptions> options, string? installRoot)
    {
        var configuredDirectory = options.Value.IdentityDirectory;
        if (!string.IsNullOrWhiteSpace(installRoot))
        {
            IdentityDirectory = Path.Combine(Path.GetFullPath(installRoot), "identity");
            StateDirectory = Path.Combine(Path.GetFullPath(installRoot), "data", "state");
            LegacyClockStatePath = Path.Combine(Path.GetFullPath(installRoot), "state", "clock-state.json");
            RolloutDirectory = Path.Combine(Path.GetFullPath(installRoot), "data", "rollout");
            BootstrapStagingDirectory = Path.Combine(Path.GetFullPath(installRoot), "data", "bootstrap");
            UpdateKeysDirectory = Path.Combine(Path.GetFullPath(installRoot), "config", "update-keys");
        }
        else if (!string.IsNullOrWhiteSpace(configuredDirectory))
        {
            IdentityDirectory = Path.GetFullPath(configuredDirectory);
            StateDirectory = Path.Combine(IdentityDirectory, "state");
            RolloutDirectory = Path.Combine(IdentityDirectory, "rollout");
            BootstrapStagingDirectory = Path.Combine(IdentityDirectory, "bootstrap");
            UpdateKeysDirectory = Path.Combine(IdentityDirectory, "update-keys");
        }
        else
        {
            IdentityDirectory = Path.Combine(AppContext.BaseDirectory, "identity");
            StateDirectory = Path.Combine(AppContext.BaseDirectory, "data", "state");
            LegacyClockStatePath = Path.Combine(AppContext.BaseDirectory, "state", "clock-state.json");
            RolloutDirectory = Path.Combine(AppContext.BaseDirectory, "data", "rollout");
            BootstrapStagingDirectory = Path.Combine(AppContext.BaseDirectory, "data", "bootstrap");
            UpdateKeysDirectory = Path.Combine(AppContext.BaseDirectory, "update-keys");
        }

        IdentityPath = Path.Combine(IdentityDirectory, "branchbox-identity.json");
        EnrollmentTokenPath = Path.Combine(IdentityDirectory, options.Value.EnrollmentTokenFileName);
        ReprovisionRequiredPath = Path.Combine(IdentityDirectory, "reprovision-required");
        DataProtectionKeysPath = Path.Combine(IdentityDirectory, "keys");
        ClockStatePath = Path.Combine(StateDirectory, "clock-state.json");
    }

    public string IdentityDirectory { get; }

    public string IdentityPath { get; }

    public string EnrollmentTokenPath { get; }

    public string ReprovisionRequiredPath { get; }

    public string DataProtectionKeysPath { get; }

    /// <summary>
    /// Kutunun kendi kalıcı durumu (saat durumu). Kurulumda <c>data/state</c>: LocalService'in
    /// yazabildiği <c>data/</c> altında. Kökteki <c>state/</c> updater'ındır ve kutuya bilinçli olarak
    /// kapalıdır (bakım işaretini kutu yazamamalı); oraya yazmak sessizce başarısız olur.
    /// </summary>
    public string StateDirectory { get; }

    public string ClockStatePath { get; }

    /// <summary>
    /// Saat durumunun eski konumu (<c>state/clock-state.json</c>). Yalnız yeni konumda dosya yokken
    /// bir kez okunur ve yeni konuma taşınır; buraya hiç yazılmaz. Eski ve yeni konum aynıysa null.
    /// </summary>
    public string? LegacyClockStatePath { get; }

    /// <summary>
    /// Rollout durumu, indirilen paketler ve UpdateAgent istek/durum dosyaları.
    /// <c>data/</c> altında: kurulum betiği LocalService'e yalnız <c>data</c>, <c>identity</c> ve
    /// <c>logs</c> için yazma izni verir; updater'ın <c>state/</c> dizini kutuya kapalıdır.
    /// </summary>
    public string RolloutDirectory { get; }

    /// <summary>
    /// Başlangıç paketinin indirilen bölümleri (<c>BootstrapSectionStaging</c>). <c>data/</c> altında:
    /// kutu servisi kurulumda yalnız <c>data</c>, <c>identity</c> ve <c>logs</c> altına yazabilir.
    /// </summary>
    public string BootstrapStagingDirectory { get; }

    /// <summary>
    /// Paket imzasını doğrulayan PUBLIC anahtarlar; updater'ın kullandığı dizinin AYNISI
    /// (<c>config/update-keys</c>). Kutu buraya yalnız okur.
    /// </summary>
    public string UpdateKeysDirectory { get; }
}
