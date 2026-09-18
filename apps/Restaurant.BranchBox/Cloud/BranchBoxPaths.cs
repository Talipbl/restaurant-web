using Microsoft.Extensions.Options;

namespace Restaurant.BranchBox.Cloud;

public sealed class BranchBoxPaths
{
    public BranchBoxPaths(IOptions<BranchBoxCloudAgentOptions> options)
    {
        var installRoot = Environment.GetEnvironmentVariable("RESTAURANT_BRANCHBOX_ROOT");
        var configuredDirectory = options.Value.IdentityDirectory;
        if (!string.IsNullOrWhiteSpace(installRoot))
        {
            IdentityDirectory = Path.Combine(Path.GetFullPath(installRoot), "identity");
            StateDirectory = Path.Combine(Path.GetFullPath(installRoot), "state");
            RolloutDirectory = Path.Combine(Path.GetFullPath(installRoot), "data", "rollout");
            UpdateKeysDirectory = Path.Combine(Path.GetFullPath(installRoot), "config", "update-keys");
        }
        else if (!string.IsNullOrWhiteSpace(configuredDirectory))
        {
            IdentityDirectory = Path.GetFullPath(configuredDirectory);
            StateDirectory = Path.Combine(IdentityDirectory, "state");
            RolloutDirectory = Path.Combine(IdentityDirectory, "rollout");
            UpdateKeysDirectory = Path.Combine(IdentityDirectory, "update-keys");
        }
        else
        {
            IdentityDirectory = Path.Combine(AppContext.BaseDirectory, "identity");
            StateDirectory = Path.Combine(AppContext.BaseDirectory, "state");
            RolloutDirectory = Path.Combine(AppContext.BaseDirectory, "data", "rollout");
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

    public string StateDirectory { get; }

    public string ClockStatePath { get; }

    /// <summary>
    /// bkz. REST-331 - rollout durumu, indirilen paketler ve UpdateAgent istek/durum dosyaları.
    /// <c>data/</c> altında: kurulum betiği LocalService'e yalnız <c>data</c>, <c>identity</c> ve
    /// <c>logs</c> için yazma izni verir; updater'ın <c>state/</c> dizini kutuya kapalıdır.
    /// </summary>
    public string RolloutDirectory { get; }

    /// <summary>
    /// Paket imzasını doğrulayan PUBLIC anahtarlar; updater'ın kullandığı dizinin AYNISI
    /// (<c>config/update-keys</c>). Kutu buraya yalnız okur.
    /// </summary>
    public string UpdateKeysDirectory { get; }
}
