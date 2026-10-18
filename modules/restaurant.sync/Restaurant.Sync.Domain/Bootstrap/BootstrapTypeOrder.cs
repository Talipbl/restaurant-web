using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace Restaurant.Sync.Bootstrap;

/// <summary>
/// Entity tiplerini yabancı anahtar bağımlılığına göre sıralar: bir tipin FK verdiği tip ondan ÖNCE
/// gelir. Owned çocukların yabancı anahtarları da köke sayılır (ör. <c>OrderLine</c> → <c>ProductVariant</c>).
///
/// <para>
/// Kutu her tipi kendi <c>SaveChanges</c>'inde yazdığı için (IDENTITY_INSERT bir oturumda tek tabloda
/// açık kalabiliyor) EF'in kendi komut sıralaması devreye giremiyor; sırayı burası kurar. Bulut kök
/// tiplerini bölümün akışına bu sırayla koyar, kutu partideki tipleri bu sırayla yazar.
/// </para>
///
/// <para>
/// Listenin dışında kalan tipler bağımlılık sayılmaz: onlar ya daha önceki bir bölümde yazılmıştır ya
/// da kutuda zaten vardır. Çözülemeyen bir döngü kalırsa (karşılıklı FK) kalan tipler verilen sırayla
/// gelir — sıralama bir iyileştirmedir, kapı değil.
/// </para>
/// </summary>
public static class BootstrapTypeOrder
{
    public static async Task<List<T>> SortAsync<T>(
        IServiceProvider serviceProvider,
        IReadOnlyList<T> items,
        Func<T, Type> typeOf)
    {
        var dependencies = new Dictionary<Type, HashSet<Type>>();

        foreach (var item in items)
        {
            var type = typeOf(item);
            var dbContext = await BootstrapDbContextResolver.GetDbContextAsync(serviceProvider, type);
            dependencies[type] = CollectPrincipals(dbContext.Model.FindEntityType(type)!, type);
        }

        var remaining = new List<T>(items);
        var ordered = new List<T>(items.Count);
        var written = new HashSet<Type>();

        while (remaining.Count > 0)
        {
            var ready = remaining
                .Where(x => dependencies[typeOf(x)].All(d => written.Contains(d) || !dependencies.ContainsKey(d)))
                .ToList();

            if (ready.Count == 0)
            {
                ordered.AddRange(remaining);
                break;
            }

            foreach (var item in ready)
            {
                ordered.Add(item);
                written.Add(typeOf(item));
                remaining.Remove(item);
            }
        }

        return ordered;
    }

    /// <summary>Tipin (owned çocukları dâhil) FK verdiği kök tipler; kendine referans sayılmaz.</summary>
    private static HashSet<Type> CollectPrincipals(IEntityType entityType, Type root)
    {
        var principals = new HashSet<Type>();

        Collect(entityType);

        return principals;

        void Collect(IEntityType current)
        {
            foreach (var foreignKey in current.GetForeignKeys())
            {
                var principal = foreignKey.PrincipalEntityType;

                if (!principal.IsOwned() && principal.ClrType != root)
                {
                    principals.Add(principal.ClrType);
                }
            }

            foreach (var navigation in current.GetNavigations().Where(n => n.TargetEntityType.IsOwned()))
            {
                Collect(navigation.TargetEntityType);
            }
        }
    }
}
