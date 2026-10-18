using System;

namespace Restaurant.Sync.Bootstrap;

/// <summary>
/// Bir bölüm uygulanırken geçerli olan kapsam bilgisi.
/// </summary>
public sealed record BootstrapImportContext(
    Guid RunId,
    Guid PackageId,
    Guid BranchBoxId,
    Guid? TenantId,
    Guid OrganizationUnitId);
