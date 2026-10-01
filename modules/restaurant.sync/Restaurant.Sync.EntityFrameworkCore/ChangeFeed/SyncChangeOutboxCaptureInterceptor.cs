using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Restaurant.Order.Entities;
using Restaurant.Products.Entities;
using Restaurant.Shared.Entities;
using Restaurant.Sync.ChangeFeed;
using Restaurant.Sync.Entities;
using Volo.Abp.Identity;
using Volo.Abp.MultiTenancy;
using Volo.Abp.PermissionManagement;

namespace Restaurant.Sync.EntityFrameworkCore.ChangeFeed;

/// <summary>
/// Yalnız bulut WebDbContext'ine kaydedilir. İlgili EF değişikliklerini payload'sız outbox
/// sinyaline çevirir; böylece ABP'nin kendi identity yazımları ve doğrudan repository yolları da
/// manager'a eklenmiş manuel bir çağrıya bağlı kalmadan aynı transaction'a girer.
/// </summary>
public sealed class SyncChangeOutboxCaptureInterceptor : SaveChangesInterceptor
{
    public override InterceptionResult<int> SavingChanges(
        DbContextEventData eventData, InterceptionResult<int> result)
    {
        CaptureChanges(eventData.Context);
        return result;
    }

    public override ValueTask<InterceptionResult<int>> SavingChangesAsync(
        DbContextEventData eventData, InterceptionResult<int> result,
        CancellationToken cancellationToken = default)
    {
        CaptureChanges(eventData.Context);
        return ValueTask.FromResult(result);
    }

    private static void CaptureChanges(DbContext? context)
    {
        if (context == null)
        {
            return;
        }

        context.ChangeTracker.DetectChanges();
        var captures = new Dictionary<(Guid TenantId, SyncChangeFeedChannel Channel, string Kind, Guid ProjectionId), Capture>();

        foreach (var entry in context.ChangeTracker.Entries().ToList())
        {
            if (entry.State is not (EntityState.Added or EntityState.Modified or EntityState.Deleted) ||
                entry.Entity is SyncChangeOutbox or SyncChangeFeedEntry or SyncChangeFeedStream or
                    SyncChangeFeedCheckpoint or SyncChangeFeedInbox)
            {
                continue;
            }

            if (!TryMap(entry, out var mapped) || !TryResolveTenantId(entry, out var tenantId))
            {
                continue;
            }

            var operation = IsDelete(entry) ? SyncChangeFeedOperation.Delete : SyncChangeFeedOperation.Upsert;
            var key = (tenantId, mapped.Channel, mapped.ProjectionKind, mapped.ProjectionId);
            captures[key] = new Capture(mapped.Channel, mapped.ProjectionKind, mapped.ProjectionId, operation);
        }

        var now = DateTime.UtcNow;
        foreach (var pair in captures)
        {
            var value = pair.Value;
            context.Set<SyncChangeOutbox>().Add(new SyncChangeOutbox(
                Guid.NewGuid(), pair.Key.TenantId, value.Channel, value.ProjectionKind,
                value.ProjectionId, value.Operation, now));
        }
    }

    internal static bool TryMap(EntityEntry entry, out Capture capture)
    {
        capture = default;
        var entity = entry.Entity;

        if (entity is ProductCategory category) return Set(SyncChangeFeedChannel.Catalog, SyncChangeFeedProjectionKinds.Category, category.Id, out capture);
        if (entity is Department department) return Set(SyncChangeFeedChannel.Catalog, SyncChangeFeedProjectionKinds.Department, department.Id, out capture);
        if (entity is Table table) return Set(SyncChangeFeedChannel.Catalog, SyncChangeFeedProjectionKinds.Table, table.Id, out capture);
        if (entity is ModifierGroup group) return Set(SyncChangeFeedChannel.Catalog, SyncChangeFeedProjectionKinds.ModifierGroup, group.Id, out capture);
        if (entity is ModifierOption option) return Set(SyncChangeFeedChannel.Catalog, SyncChangeFeedProjectionKinds.ModifierGroup, option.ModifierGroupId, out capture);
        if (entity is ModifierOptionOrganizationUnit optionOu) return Set(SyncChangeFeedChannel.Catalog, SyncChangeFeedProjectionKinds.ModifierOption, optionOu.ModifierOptionId, out capture);
        if (entity is Product product) return Set(SyncChangeFeedChannel.Catalog, SyncChangeFeedProjectionKinds.Product, product.Id, out capture);
        if (entity is ProductVariant variant) return Set(SyncChangeFeedChannel.Catalog, SyncChangeFeedProjectionKinds.Product, variant.ProductId, out capture);
        if (entity is ProductVariantPrice price) return Set(SyncChangeFeedChannel.Catalog, SyncChangeFeedProjectionKinds.ProductVariant, price.ProductVariantId, out capture);
        if (entity is ProductBarcode barcode) return Set(SyncChangeFeedChannel.Catalog, SyncChangeFeedProjectionKinds.ProductVariant, barcode.ProductVariantId, out capture);
        if (entity is ProductOrganizationUnit productOu) return Set(SyncChangeFeedChannel.Catalog, SyncChangeFeedProjectionKinds.ProductVariant, productOu.ProductVariantId, out capture);
        if (entity is ProductComponent component) return Set(SyncChangeFeedChannel.Catalog, SyncChangeFeedProjectionKinds.ProductVariant, component.ProductVariantId, out capture);
        if (entity is ProductModifierGroupAssignment assignment) return Set(SyncChangeFeedChannel.Catalog, SyncChangeFeedProjectionKinds.Product, assignment.ProductId, out capture);
        if (entity is Menu menu) return Set(SyncChangeFeedChannel.Catalog, SyncChangeFeedProjectionKinds.Menu, menu.Id, out capture);
        if (entity is MenuItem menuItem) return Set(SyncChangeFeedChannel.Catalog, SyncChangeFeedProjectionKinds.Menu, menuItem.MenuId, out capture);
        if (entity is Campaign campaign) return Set(SyncChangeFeedChannel.Catalog, SyncChangeFeedProjectionKinds.Campaign, campaign.Id, out capture);
        if (entity is UserPin pin && PinMaterialChanged(entry)) return Set(SyncChangeFeedChannel.Identity, SyncChangeFeedProjectionKinds.Pin, pin.Id, out capture);
        if (entity is IdentityUser user) return Set(SyncChangeFeedChannel.Identity, SyncChangeFeedProjectionKinds.User, user.Id, out capture);
        if (entity is IdentityRole role) return Set(SyncChangeFeedChannel.Identity, SyncChangeFeedProjectionKinds.Role, role.Id, out capture);
        if (entity is OrganizationUnit ou) return Set(SyncChangeFeedChannel.Identity, SyncChangeFeedProjectionKinds.OrganizationUnit, ou.Id, out capture);
        if (entity is IdentityUserRole userRole) return Set(SyncChangeFeedChannel.Identity, SyncChangeFeedProjectionKinds.User, userRole.UserId, out capture);
        if (entity is IdentityUserOrganizationUnit userOu) return Set(SyncChangeFeedChannel.Identity, SyncChangeFeedProjectionKinds.User, userOu.UserId, out capture);
        if (entity is PermissionGrant grant) return Set(SyncChangeFeedChannel.Identity, SyncChangeFeedProjectionKinds.Permission, grant.Id, out capture);

        return TryMapOwned(entry, out capture);
    }

    private static bool TryMapOwned(EntityEntry entry, out Capture capture)
    {
        capture = default;
        var typeName = entry.Metadata.ClrType.Name;
        if (typeName.StartsWith("Campaign", StringComparison.Ordinal) && TryGuid(entry, "CampaignId", out var campaignId))
            return Set(SyncChangeFeedChannel.Catalog, SyncChangeFeedProjectionKinds.Campaign, campaignId, out capture);
        if (typeName.StartsWith("Menu", StringComparison.Ordinal) && TryGuid(entry, "MenuId", out var menuId))
            return Set(SyncChangeFeedChannel.Catalog, SyncChangeFeedProjectionKinds.Menu, menuId, out capture);
        if (typeName == "ModifierIngredientDelta" && TryGuid(entry, "ModifierOptionId", out var optionId))
            return Set(SyncChangeFeedChannel.Catalog, SyncChangeFeedProjectionKinds.ModifierOption, optionId, out capture);
        return false;
    }

    private static bool TryResolveTenantId(EntityEntry entry, out Guid tenantId)
    {
        if (entry.Entity is IMultiTenant multiTenant && multiTenant.TenantId.HasValue)
        {
            tenantId = multiTenant.TenantId.Value;
            return true;
        }

        if (TryGuid(entry, "TenantId", out tenantId))
        {
            return true;
        }

        var ownership = entry.Metadata.FindOwnership();
        if (ownership != null)
        {
            var principalValues = ownership.Properties.Select(p => entry.Property(p.Name).CurrentValue).ToArray();
            var principal = entry.Context.ChangeTracker.Entries()
                .FirstOrDefault(candidate => candidate.Metadata == ownership.PrincipalEntityType &&
                    ownership.PrincipalKey.Properties.Select((p, index) =>
                        Equals(candidate.Property(p.Name).CurrentValue, principalValues[index])).All(x => x));
            if (principal != null)
            {
                return TryResolveTenantId(principal, out tenantId);
            }
        }

        tenantId = default;
        return false;
    }

    private static bool PinMaterialChanged(EntityEntry entry)
        => entry.State is EntityState.Added or EntityState.Deleted ||
           entry.Property(nameof(UserPin.PinHash)).IsModified ||
           entry.Property(nameof(UserPin.PinSetAt)).IsModified;

    private static bool IsDelete(EntityEntry entry)
        => entry.State == EntityState.Deleted ||
           entry.Metadata.FindProperty("IsDeleted") != null &&
           entry.Property("IsDeleted").CurrentValue is true;

    private static bool TryGuid(EntityEntry entry, string name, out Guid value)
    {
        var property = entry.Metadata.FindProperty(name);
        var raw = property == null ? null : entry.Property(name).CurrentValue ?? entry.Property(name).OriginalValue;
        if (raw is Guid guid && guid != Guid.Empty)
        {
            value = guid;
            return true;
        }

        value = default;
        return false;
    }

    private static bool Set(SyncChangeFeedChannel channel, string kind, Guid id, out Capture capture)
    {
        capture = new Capture(channel, kind, id, SyncChangeFeedOperation.Upsert);
        return id != Guid.Empty;
    }

    internal readonly record struct Capture(SyncChangeFeedChannel Channel, string ProjectionKind,
        Guid ProjectionId, SyncChangeFeedOperation Operation);
}
