using System;

namespace Restaurant.Shared.Authority;

/// <summary>
/// Geçerli yazma otoritesi. <paramref name="ExpectedOwnershipVersion"/> yalnızca replay gibi
/// gecikmeli komutlarda doldurulur ve eski sahibin komutlarını fence etmek için kullanılır.
/// </summary>
public sealed record WriteAuthority(
    WriteAuthorityKind Kind,
    Guid? OrganizationUnitId = null,
    long? ExpectedOwnershipVersion = null)
{
    public static WriteAuthority Cloud { get; } = new(WriteAuthorityKind.Cloud);

    public static WriteAuthority Branch(Guid organizationUnitId, long? expectedOwnershipVersion = null)
    {
        if (organizationUnitId == Guid.Empty)
        {
            throw new ArgumentException("Branch organization unit cannot be empty.", nameof(organizationUnitId));
        }
        return new WriteAuthority(WriteAuthorityKind.Branch, organizationUnitId, expectedOwnershipVersion);
    }
}
