using System;

namespace Restaurant.Sync.Runtime;

public class DefinitionSyncOptions
{
    public const string SectionName = "BranchBox:DefinitionSync";
    public Guid? TenantId { get; set; }
    public Guid OrganizationUnitId { get; set; }
    public string? CloudBaseUrl { get; set; }
    public TimeSpan Interval { get; set; } = TimeSpan.FromMinutes(2);
    public TimeSpan DisabledPollInterval { get; set; } = TimeSpan.FromMinutes(15);
    public TimeSpan ProvisioningPollInterval { get; set; } = TimeSpan.FromSeconds(30);
    public TimeSpan BaseRetryDelay { get; set; } = TimeSpan.FromSeconds(30);
    public TimeSpan MaxRetryDelay { get; set; } = TimeSpan.FromMinutes(15);
    public TimeSpan StaleThreshold { get; set; } = TimeSpan.FromHours(24);
    public TimeSpan RequestTimeout { get; set; } = TimeSpan.FromMinutes(2);
    public bool IsConfigured => !string.IsNullOrWhiteSpace(CloudBaseUrl);
}
