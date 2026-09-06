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
        }
        else if (!string.IsNullOrWhiteSpace(configuredDirectory))
        {
            IdentityDirectory = Path.GetFullPath(configuredDirectory);
            StateDirectory = Path.Combine(IdentityDirectory, "state");
        }
        else
        {
            IdentityDirectory = Path.Combine(AppContext.BaseDirectory, "identity");
            StateDirectory = Path.Combine(AppContext.BaseDirectory, "state");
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
}
