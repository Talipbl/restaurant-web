using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Metadata;
using Restaurant.Shared.Authority;
using Restaurant.Sync.Bootstrap;

namespace Restaurant.Sync.Tests.Events.Equality;

/// <summary>
/// Kutudaki ve buluttaki aggregate'i EF modeli üzerinden alan alan karşılaştırır. Alan listesi elle
/// tutulmaz: modele eklenen her alan kendiliğinden karşılaştırmaya girer. Owned çocuklar eşleme
/// anahtarıyla (yoksa birincil anahtarla) eşlenir.
/// </summary>
public static class AggregateComparer
{
    /// <summary>
    /// Karşılaştırma dışı alanlar ve gerekçeleri. Liste yalnız burada durur.
    /// <list type="bullet">
    /// <item>Eşzamanlılık damgası: her veritabanı kendi yazımında yeni damga üretir.</item>
    /// <item>Eşleme anahtarı olan owned çocuğun birincil anahtarı: veritabanı üretir, her veritabanında yereldir (ör. sipariş satırının <c>Id</c>'si).</item>
    /// <item>Sahiplik alanları: bulutun otoritesidir; bulut sahipliği devredebilir ya da bırakabilir.</item>
    /// </list>
    /// </summary>
    public static bool IsExcluded(IEntityType entityType, IProperty property) =>
        property.IsConcurrencyToken ||
        (entityType.IsOwned() && property.IsPrimaryKey() && BootstrapRowSerializer.FindSyncMatchKey(entityType) != null) ||
        (typeof(IBranchOwnedAggregate).IsAssignableFrom(entityType.ClrType) && OwnershipFields.Contains(property.Name));

    private static readonly HashSet<string> OwnershipFields = new(StringComparer.Ordinal)
    {
        nameof(IBranchOwnedAggregate.OwnerOrganizationUnitId),
        nameof(IBranchOwnedAggregate.OwnershipAcquiredAt),
        nameof(IBranchOwnedAggregate.OwnershipVersion)
    };

    /// <summary>Farklılıklar; her satır "aggregate.alan: kutu ≠ bulut" biçimindedir. Boşsa aynıdır.</summary>
    public static List<string> Compare(EntityEntry box, EntityEntry cloud) =>
        Compare(box.Metadata, BootstrapRowSerializer.ToRow(box), BootstrapRowSerializer.ToRow(cloud), box.Metadata.ClrType.Name);

    public static List<string> Compare(IEntityType entityType, BootstrapRow box, BootstrapRow cloud, string path)
    {
        var differences = new List<string>();

        foreach (var property in entityType.GetProperties())
        {
            if (IsExcluded(entityType, property) ||
                !box.Values.TryGetValue(property.Name, out var boxValue))
            {
                continue;
            }

            cloud.Values.TryGetValue(property.Name, out var cloudValue);
            var left = Normalize(property, boxValue);
            var right = Normalize(property, cloudValue);

            if (!string.Equals(left, right, StringComparison.Ordinal))
            {
                differences.Add($"{path}.{property.Name}: kutu={left} bulut={right}");
            }
        }

        foreach (var navigation in entityType.GetNavigations().Where(n => n.TargetEntityType.IsOwned()))
        {
            var target = navigation.TargetEntityType;
            box.Owned.TryGetValue(navigation.Name, out var boxChildren);
            cloud.Owned.TryGetValue(navigation.Name, out var cloudChildren);
            boxChildren ??= new List<BootstrapRow>();
            cloudChildren ??= new List<BootstrapRow>();

            var key = BootstrapRowSerializer.FindSyncMatchKey(target)?.Name;
            var ownership = target.FindOwnership()!;
            var keyNames = key != null
                ? new[] { key }
                : target.FindPrimaryKey()!.Properties.Where(p => !ownership.Properties.Contains(p)).Select(p => p.Name).ToArray();

            string KeyOf(BootstrapRow row) => string.Join("|", keyNames.Select(k => row.Values.TryGetValue(k, out var v) ? v.GetRawText() : "∅"));

            var cloudByKey = cloudChildren.ToDictionary(KeyOf, StringComparer.Ordinal);
            foreach (var child in boxChildren)
            {
                var childKey = KeyOf(child);
                var childPath = $"{path}/{navigation.Name}[{string.Join(",", keyNames)}={childKey}]";
                if (!cloudByKey.Remove(childKey, out var match))
                {
                    differences.Add($"{childPath}: bulutta yok");
                    continue;
                }

                differences.AddRange(Compare(target, child, match, childPath));
            }

            differences.AddRange(cloudByKey.Keys.Select(k => $"{path}/{navigation.Name}[{string.Join(",", keyNames)}={k}]: kutuda yok"));
        }

        return differences;
    }

    /// <summary>Değerin tipine göre karşılaştırılabilir metni; zaman değerleri UTC'ye çevrilir.</summary>
    private static string Normalize(IProperty property, JsonElement value)
    {
        if (value.ValueKind == JsonValueKind.Undefined)
        {
            return "∅";
        }

        var typed = BootstrapRowSerializer.ReadValue(property, value);
        return typed switch
        {
            null => "null",
            DateTime time => (time.Kind == DateTimeKind.Unspecified ? DateTime.SpecifyKind(time, DateTimeKind.Utc) : time.ToUniversalTime()).ToString("O"),
            decimal number => number.ToString("0.############################", System.Globalization.CultureInfo.InvariantCulture),
            _ => JsonSerializer.Serialize(typed, property.ClrType, BootstrapJson.Options)
        };
    }
}
