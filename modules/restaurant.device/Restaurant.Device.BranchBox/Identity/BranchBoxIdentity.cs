using System;

namespace Restaurant.Devices.Identity;

/// <summary>Kutunun sürüm dizinleri dışında saklanan kalıcı bulut kimliği.</summary>
public sealed class BranchBoxIdentity
{
    public const int CurrentFormatVersion = 1;

    public int FormatVersion { get; init; } = CurrentFormatVersion;

    public Guid BoxId { get; init; }

    public Guid TenantId { get; init; }

    public Guid OrganizationUnitId { get; init; }

    public string Credential { get; init; } = string.Empty;

    public DateTime ProvisionedAt { get; init; }

    public DateTime? RevokedAt { get; init; }

    public bool IsRevoked => RevokedAt.HasValue;
}
