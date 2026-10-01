using System;

namespace Restaurant.Sync.BranchCommands;

public class BranchCommandOptions
{
    public const string SectionName = "BranchBox:BranchCommands";
    public Guid? TenantId { get; set; }
    public Guid OrganizationUnitId { get; set; }
    public string? CloudBaseUrl { get; set; }
    public TimeSpan PollInterval { get; set; } = TimeSpan.FromSeconds(5);
    public TimeSpan BaseRetryDelay { get; set; } = TimeSpan.FromSeconds(15);
    public TimeSpan MaxRetryDelay { get; set; } = TimeSpan.FromMinutes(15);
    public TimeSpan RequestTimeout { get; set; } = TimeSpan.FromMinutes(1);
    public int MaxAttempts { get; set; } = 12;
    public bool IsConfigured => !string.IsNullOrWhiteSpace(CloudBaseUrl) && OrganizationUnitId != Guid.Empty;
}

