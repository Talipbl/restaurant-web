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
        }
        else if (!string.IsNullOrWhiteSpace(configuredDirectory))
        {
            IdentityDirectory = Path.GetFullPath(configuredDirectory);
        }
        else
        {
            IdentityDirectory = Path.Combine(AppContext.BaseDirectory, "identity");
        }

        IdentityPath = Path.Combine(IdentityDirectory, "branchbox-identity.json");
        EnrollmentTokenPath = Path.Combine(IdentityDirectory, options.Value.EnrollmentTokenFileName);
        ReprovisionRequiredPath = Path.Combine(IdentityDirectory, "reprovision-required");
        DataProtectionKeysPath = Path.Combine(IdentityDirectory, "keys");
    }

    public string IdentityDirectory { get; }

    public string IdentityPath { get; }

    public string EnrollmentTokenPath { get; }

    public string ReprovisionRequiredPath { get; }

    public string DataProtectionKeysPath { get; }
}
