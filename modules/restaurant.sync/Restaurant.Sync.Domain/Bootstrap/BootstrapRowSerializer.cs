using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Metadata;
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using Restaurant.Shared.Sync;

namespace Restaurant.Sync.Bootstrap;

/// <summary>
/// Bir entity satırının (ve owned çocuklarının) tel üzerindeki şekli.
///
/// <para>
/// Değerler <b>EF sütun adıyla</b> tutulur, CLR property'siyle değil. Sebep somut ve pahalı
/// öğrenildi: entity'ler System.Text.Json ile doğrudan serileştirildiğinde <c>private set</c>
/// alanlar sessizce kayboluyordu — <c>OrderSequence.LastNumber</c> 3 olarak gidip 0 olarak
/// geliyor, kutu sipariş numarasını baştan üretip buluttakilerle çakışıyordu. Aynı kayıp denetim
/// alanlarını, <c>IsDeleted</c>'ı ve <c>ConcurrencyStamp</c>'i de vuruyordu.
/// </para>
/// </summary>
public class BootstrapRow
{
    public Dictionary<string, JsonElement> Values { get; set; } = new(StringComparer.Ordinal);

    /// <summary>Owned koleksiyon/tekil navigasyonlar: navigasyon adı → çocuk satırlar.</summary>
    public Dictionary<string, List<BootstrapRow>> Owned { get; set; } = new(StringComparer.Ordinal);
}

/// <summary>
/// Satırları EF model metadata'sı üzerinden okur ve yazar.
///
/// <para>
/// EF, backing field'lara doğrudan erişir: <c>private set</c>, <c>protected set</c> ya da hiç
/// setter'ı olmayan bir alan da okunur ve yazılır. Bootstrap'ın "kimlik, denetim alanları ve
/// soft-delete aynen korunur" sözü (ADR.md, 2026-09-09) ancak bu yolla tutulabilir.
/// </para>
///
/// <para>
/// Owned çocukların <b>shadow</b> yabancı anahtarları serileştirilmez: kök üzerinden navigasyonla
/// kurulduklarında EF onları kendisi doldurur. Owned tipin kendi anahtarı (ör. <c>OrderLine.Id</c>)
/// shadow değildir ve taşınır: satır kimliği korunmak zorundadır.
/// </para>
/// </summary>
public static class BootstrapRowSerializer
{
    /* ========================================
     * OKUMA (bulut)
     * ======================================== */

    /// <param name="temporaryValuesAsDefault">
    /// Kayıt sırasında okunan girişte veritabanının henüz üretmediği değerler (ör. yeni owned satırın
    /// identity kimliği) geçici bir sayı taşır. <c>true</c> ise bu değerler tipin varsayılanı olarak
    /// yazılır: alan gövdede kalır (eksik alan "bilinmiyor" demek olurdu) ama sahte bir sayı taşımaz.
    /// </param>
    public static BootstrapRow ToRow(EntityEntry entry, bool temporaryValuesAsDefault = false)
    {
        var row = new BootstrapRow();

        foreach (var property in entry.Metadata.GetProperties())
        {
            if (property.IsShadowProperty() && IsOwnershipKey(entry.Metadata, property))
            {
                continue;
            }

            var propertyEntry = entry.Property(property.Name);
            var value = temporaryValuesAsDefault && propertyEntry.IsTemporary
                ? (property.ClrType.IsValueType ? Activator.CreateInstance(property.ClrType) : null)
                : propertyEntry.CurrentValue;

            row.Values[property.Name] = JsonSerializer.SerializeToElement(
                value, property.ClrType, BootstrapJson.Options);
        }

        foreach (var navigation in entry.Metadata.GetNavigations().Where(n => n.TargetEntityType.IsOwned()))
        {
            var children = new List<BootstrapRow>();

            foreach (var child in EnumerateOwned(entry, navigation))
            {
                children.Add(ToRow(entry.Context.Entry(child), temporaryValuesAsDefault));
            }

            row.Owned[navigation.Name] = children;
        }

        return row;
    }

    /* ========================================
     * YAZMA (kutu)
     * ======================================== */

    /// <summary>
    /// Satırı yeni bir entity olarak ekler. Entity domain ctor'undan GEÇMEZ (salt kopya; bkz.
    /// <c>CatalogSnapshotApplier</c>) — korumalı ctor ile yaratılır ve bütün değerler EF
    /// üzerinden yazılır.
    /// </summary>
    public static object Insert(DbContext dbContext, IEntityType entityType, BootstrapRow row, BootstrapRowWriteOptions? options = null)
    {
        options ??= BootstrapRowWriteOptions.Default;

        // Anahtar, nesne İZLEMEYE ALINMADAN önce yazılır. Sonradan yazmak
        // (Add → ApplyValues) owned çocukların yabancı anahtarını kökün o anki GEÇİCİ anahtarına
        // bağlıyor; anahtar sonradan değişince çocuklar başka bir sahibi gösterir hâle geliyor.
        // Sahibiyle aynı satıra yazılan owned tekil referansta (table splitting, ör.
        // TenantProfile.BillingAddress) bunun sonucu, aynı tabloya hem INSERT hem UPDATE
        // planlanması ve UPDATE'in sıfır satır etkilemesiydi — hata "eşzamanlılık" kılığında
        // geliyordu. Aynı kural owned koleksiyonlarda zaten uygulanıyor (bkz. CreateWithKey).
        var entity = CreateWithKey(entityType, row, options);
        var entry = dbContext.Add(entity);

        ApplyValues(entry, row, options, isRoot: true);
        ReplaceOwned(dbContext, entry, row, options);

        return entity;
    }

    /// <summary>
    /// Mevcut satırı paketteki hâline getirir. Owned koleksiyonlar birleştirilmez, BÜTÜN olarak
    /// yenilenir — katalog kanalıyla aynı kural (ADR 2026-09-05).
    /// </summary>
    public static void Update(DbContext dbContext, EntityEntry entry, BootstrapRow row, BootstrapRowWriteOptions? options = null)
    {
        options ??= BootstrapRowWriteOptions.Default;
        ApplyValues(entry, row, options, isRoot: true);
        ReplaceOwned(dbContext, entry, row, options);
    }

    /// <summary>
    /// Owned tipin, veritabanları arasında aynı kalan eşleme anahtarı (<see cref="SyncMatchKeyAnnotation"/>);
    /// yoksa <c>null</c>.
    /// </summary>
    public static IProperty? FindSyncMatchKey(IEntityType entityType) =>
        entityType.GetProperties().FirstOrDefault(p => p.FindRuntimeAnnotation(SyncMatchKeyAnnotation.Name) != null);

    /// <summary>Satırın birincil anahtar değerleri, tipleriyle; <c>Find</c> için.</summary>
    public static object?[] ReadKey(IEntityType entityType, BootstrapRow row)
    {
        return entityType.FindPrimaryKey()!.Properties
            .Select(p => ReadValue(p, row.Values[p.Name]))
            .ToArray();
    }

    public static object? ReadValue(IProperty property, JsonElement value)
        => value.Deserialize(property.ClrType, BootstrapJson.Options);

    private static void ApplyValues(EntityEntry entry, BootstrapRow row, BootstrapRowWriteOptions options, bool isRoot = false)
    {
        foreach (var property in entry.Metadata.GetProperties())
        {
            if (!row.Values.TryGetValue(property.Name, out var value))
            {
                continue;
            }

            // Mevcut kökte korunan alanlar (ör. bulutun otoritesindeki sahiplik) gövdeden yazılmaz.
            if (isRoot && entry.State != EntityState.Added && options.PreservedOnUpdate.Contains(property.Name))
            {
                continue;
            }

            // Eşleme anahtarıyla bulunan owned çocuğun kendi kimliği her veritabanında yereldir;
            // yeni çocukta veritabanı üretir.
            if (IsLocalKey(entry.Metadata, property, options))
            {
                continue;
            }

            // Birincil anahtar mevcut satırda değiştirilemez; zaten eşleşerek bulundu.
            if (entry.State != EntityState.Added && property.IsPrimaryKey())
            {
                continue;
            }

            // Eşzamanlılık belirteci (ABP'de ConcurrencyStamp) mevcut satırda YAZILMAZ. ABP
            // kaydederken belirtecin güncel değerini "beklenen orijinal" olarak kullanır; paketteki
            // damga yerel satırınkiyle tutmadığı için UPDATE sıfır satır etkiler ve aynı paketin
            // ikinci uygulaması eşzamanlılık hatasıyla düşerdi. Bootstrap otoritatif kopyadır —
            // yarışacağı bir yazar yok; yeni damgayı ABP üretir. Eklemede ise kopyalanır.
            if (entry.State != EntityState.Added && property.IsConcurrencyToken)
            {
                continue;
            }

            entry.Property(property.Name).CurrentValue = ReadValue(property, value);
        }
    }

    /// <summary>
    /// Owned koleksiyonu paketteki hâle getirir: sonuç "bütün olarak yenile" ile aynıdır, ama
    /// çocuklar <b>anahtarla eşleştirilir</b>. Aynı anahtarlı çocuğu yeni bir örnekle değiştirmek EF'te
    /// kimlik çakışması verir (<c>OrderLine.Id</c> ve <c>(OrderLineId, Position)</c> korunduğu için
    /// ikinci uygulamada anahtarlar birebir aynı): eşleşen çocuk yerinde güncellenir, yeni çocuk
    /// eklenir, pakette olmayan silinir.
    /// </summary>
    private static void ReplaceOwned(DbContext dbContext, EntityEntry entry, BootstrapRow row, BootstrapRowWriteOptions options)
    {
        foreach (var navigation in entry.Metadata.GetNavigations().Where(n => n.TargetEntityType.IsOwned()))
        {
            if (!row.Owned.TryGetValue(navigation.Name, out var children))
            {
                continue;
            }

            var target = navigation.TargetEntityType;
            var existing = EnumerateOwned(entry, navigation).ToList();

            if (navigation.IsCollection)
            {
                var accessor = navigation.GetCollectionAccessor()!;

                // Sahibe bağlanan FK anahtarın parçası olsa da eşleştirmede kullanılmaz: kökün
                // içinde zaten aynıdır ve pakette taşınmaz.
                var ownership = target.FindOwnership()!;
                var syncMatchKey = options.MatchOwnedBySyncKey ? FindSyncMatchKey(target) : null;
                var matchKey = syncMatchKey != null
                    ? new List<IProperty> { syncMatchKey }
                    : target.FindPrimaryKey()!.Properties
                        .Where(p => !ownership.Properties.Contains(p))
                        .ToList();

                var byKey = matchKey.Count == 0
                    ? new Dictionary<string, object>()
                    : existing.ToDictionary(
                        child => KeyString(matchKey.Select(p => dbContext.Entry(child).Property(p.Name).CurrentValue)),
                        StringComparer.Ordinal);

                var kept = new HashSet<object>(ReferenceEqualityComparer.Instance);

                foreach (var child in children)
                {
                    var key = KeyString(matchKey.Select(p => ReadValue(p, child.Values[p.Name])));

                    if (matchKey.Count > 0 && byKey.TryGetValue(key, out var match))
                    {
                        var matchEntry = dbContext.Entry(match);
                        ApplyValues(matchEntry, child, options);
                        ReplaceOwned(dbContext, matchEntry, child, options);
                        kept.Add(match);
                        continue;
                    }

                    var owned = CreateWithKey(target, child, options);
                    accessor.Add(entry.Entity, owned, forMaterialization: false);

                    dbContext.ChangeTracker.DetectChanges();
                    var ownedEntry = dbContext.Entry(owned);

                    // Mevcut bir köke, paketten açık kimlikle gelen yeni owned çocuk EF
                    // tarafından Modified algılanabilir. Satır veritabanında yoksa UPDATE
                    // sıfır satır etkiler ve sahte bir eşzamanlılık hatası üretir.
                    ownedEntry.State = EntityState.Added;
                    ApplyValues(ownedEntry, child, options);
                    ReplaceOwned(dbContext, ownedEntry, child, options);
                }

                foreach (var stale in existing.Where(x => !kept.Contains(x)))
                {
                    accessor.Remove(entry.Entity, stale);
                }
            }
            else if (children.Count == 1)
            {
                // Tekil owned referansın anahtarı sahibinin anahtarıdır: mevcut örnek varsa yerinde
                // güncellenir, yeni örnekle değiştirmek aynı kimlik çakışmasını verirdi.
                var owned = existing.SingleOrDefault();

                if (owned == null)
                {
                    owned = CreateWithKey(target, children[0], options);
                    entry.Reference(navigation.Name).CurrentValue = owned;
                    dbContext.ChangeTracker.DetectChanges();
                }

                var ownedEntry = dbContext.Entry(owned);

                ApplyValues(ownedEntry, children[0], options);

                // Owned tekil referans sahibiyle AYNI satıra yazılır (table
                // splitting, ör. TenantProfile.BillingAddress → BillingAddress_* sütunları).
                // Sahibi yeni ekleniyorsa çocuk da "eklenen" olmalıdır: değer yazmak onu
                // Modified'a düşürüyor ve EF aynı tabloya hem UPDATE hem INSERT planlıyor.
                // UPDATE önce gidince henüz var olmayan satırı 0 kez etkiliyor ve grup
                // transaction'ı AbpDbConcurrencyException ile geri alınıyordu — belirti
                // "eşzamanlılık" gibi görünüyor, oysa sıralama hatası.
                if (entry.State == EntityState.Added && ownedEntry.State != EntityState.Added)
                {
                    ownedEntry.State = EntityState.Added;
                }

                ReplaceOwned(dbContext, ownedEntry, children[0], options);
            }
        }
    }

    /// <summary>
    /// Owned örneği anahtarı DOLU olarak yaratır. Anahtar izlemeye alındıktan sonra yazılsaydı,
    /// iki çocuk o an varsayılan anahtarla (<c>Position = 0</c>) izleyiciye girer ve ikincisi
    /// birincisiyle çakışırdı. Değer backing field'a yazılır (<c>private set</c> dâhil).
    /// </summary>
    private static object CreateWithKey(IEntityType entityType, BootstrapRow row, BootstrapRowWriteOptions options)
    {
        var instance = Activator.CreateInstance(entityType.ClrType, nonPublic: true)!;

        foreach (var property in entityType.FindPrimaryKey()!.Properties.Where(p => !p.IsShadowProperty()))
        {
            if (IsLocalKey(entityType, property, options))
            {
                continue;
            }

            if (!row.Values.TryGetValue(property.Name, out var value))
            {
                continue;
            }

            var converted = ReadValue(property, value);

            if (property.FieldInfo != null)
            {
                property.FieldInfo.SetValue(instance, converted);
            }
            else
            {
                property.PropertyInfo?.SetValue(instance, converted);
            }
        }

        return instance;
    }

    private static string KeyString(IEnumerable<object?> values) =>
        string.Join("|", values.Select(v => v?.ToString() ?? "∅"));

    /* ========================================
     * YARDIMCILAR
     * ======================================== */

    private static IEnumerable<object> EnumerateOwned(EntityEntry entry, INavigation navigation)
    {
        var value = entry.Navigation(navigation.Name).CurrentValue;

        return value switch
        {
            null => Enumerable.Empty<object>(),
            IEnumerable collection when navigation.IsCollection => collection.Cast<object>(),
            _ => new[] { value }
        };
    }

    /// <summary>
    /// Eşleme anahtarı taşıyan owned tipte veritabanının ürettiği birincil anahtar: değer her
    /// veritabanında yereldir ve gövdeden yazılmaz.
    /// </summary>
    private static bool IsLocalKey(IEntityType entityType, IProperty property, BootstrapRowWriteOptions options) =>
        options.MatchOwnedBySyncKey &&
        property.IsPrimaryKey() &&
        property.ValueGenerated == ValueGenerated.OnAdd &&
        FindSyncMatchKey(entityType) != null;

    /// <summary>Owned tipin sahibine bağlanan shadow yabancı anahtarı mı.</summary>
    private static bool IsOwnershipKey(IEntityType entityType, IProperty property)
    {
        var ownership = entityType.FindOwnership();

        return ownership != null && ownership.Properties.Contains(property);
    }
}

/// <summary>Satır yazımının başlangıç paketinden farklı davranması gereken yerler.</summary>
public sealed class BootstrapRowWriteOptions
{
    /// <summary>Başlangıç paketi: owned çocuklar birincil anahtarla eşlenir, her değer yazılır.</summary>
    public static BootstrapRowWriteOptions Default { get; } = new();

    /// <summary>
    /// Owned çocuk, eşleme anahtarı varsa onunla eşlenir ve kendi (yerel) birincil anahtarı gövdeden
    /// yazılmaz. Başlangıç paketi bunu kullanmaz: kutu satır kimliğini buluttakiyle aynı tutar.
    /// </summary>
    public bool MatchOwnedBySyncKey { get; init; }

    /// <summary>Var olan kökte gövdeden yazılmayan alanlar.</summary>
    public IReadOnlySet<string> PreservedOnUpdate { get; init; } = new HashSet<string>();
}
