using System;
using Microsoft.EntityFrameworkCore.Metadata;

namespace Restaurant.Sync.Bootstrap;

/// <summary>Satırın kiracı ya da şube alanının beklenenden farklı olduğu yer.</summary>
public sealed record BootstrapRowScopeMismatch(string EntityType, string Field, Guid? Expected, Guid? Actual);

/// <summary>
/// Tel üzerinden gelen satırın kiracı ve şube sınırını doğrular. Kontrol owned çocuklara da iner:
/// satırın kendisi doğru şubeyi gösterse de bir çocuğu komşu şubeyi gösterebilir. Satırda kiracı ya
/// da şube alanı yoksa o alan kontrol edilmez.
/// </summary>
public static class BootstrapRowScope
{
    public static BootstrapRowScopeMismatch? FindMismatch(
        IEntityType entityType,
        BootstrapRow row,
        Guid? tenantId,
        Guid organizationUnitId)
    {
        if (TryRead<Guid?>(entityType, row, "TenantId", out var actualTenantId) && actualTenantId != tenantId)
        {
            return new BootstrapRowScopeMismatch(entityType.ClrType.Name, "TenantId", tenantId, actualTenantId);
        }

        if (TryRead<Guid>(entityType, row, "OrganizationUnitId", out var actualOrganizationUnitId) &&
            actualOrganizationUnitId != organizationUnitId)
        {
            return new BootstrapRowScopeMismatch(
                entityType.ClrType.Name, "OrganizationUnitId", organizationUnitId, actualOrganizationUnitId);
        }

        foreach (var (navigationName, children) in row.Owned)
        {
            var target = entityType.FindNavigation(navigationName)?.TargetEntityType;

            if (target == null)
            {
                continue;
            }

            foreach (var child in children)
            {
                var mismatch = FindMismatch(target, child, tenantId, organizationUnitId);
                if (mismatch != null)
                {
                    return mismatch;
                }
            }
        }

        return null;
    }

    private static bool TryRead<T>(IEntityType entityType, BootstrapRow row, string propertyName, out T? value)
    {
        value = default;

        var property = entityType.FindProperty(propertyName);

        if (property == null || !row.Values.TryGetValue(propertyName, out var element))
        {
            return false;
        }

        value = (T?)BootstrapRowSerializer.ReadValue(property, element);
        return true;
    }
}
