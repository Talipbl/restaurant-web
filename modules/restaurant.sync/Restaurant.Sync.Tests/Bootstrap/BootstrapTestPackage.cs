using Restaurant.Sync.Bootstrap;
using Restaurant.Sync.Bootstrap.Payloads;
using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Threading.Tasks;

namespace Restaurant.Sync.Tests.Bootstrap;

/// <summary>
/// Testlerin paket bölümü kurulumu: entity'lerden ya da satırlardan kök grup akışı üretir ve sıkıştırır
/// (bulutun <c>ExportForPackageAsync</c> çıktısının testteki karşılığı).
///
/// <para>
/// Entity'ler veritabanına YAZILMAZ; iş birimi içinde EF entry'si üzerinden satıra çevrilir. Böylece
/// satırlar gerçek satır serileştirmesinden geçer.
/// </para>
/// </summary>
public static class BootstrapTestPackage
{
    /// <summary>Her entity bağsız bir kök grup olur. İş birimi içinde çağrılmalıdır.</summary>
    public static async Task<List<BootstrapRootGroup>> RootsAsync(IServiceProvider serviceProvider, IEnumerable<object> roots)
    {
        var groups = new List<BootstrapRootGroup>();

        foreach (var root in roots)
        {
            groups.Add(await GroupAsync(serviceProvider, root, linkProperty: null));
        }

        return groups;
    }

    /// <summary>
    /// Kök ve ona <paramref name="linkProperty"/> alanıyla bağlı satırlardan bir grup. Bağlı entity'ler
    /// tiplerine göre, verilen sırayla kümelenir. İş birimi içinde çağrılmalıdır.
    /// </summary>
    public static async Task<BootstrapRootGroup> GroupAsync(
        IServiceProvider serviceProvider, object root, string? linkProperty, params object[] attached)
    {
        var group = new BootstrapRootGroup
        {
            Type = root.GetType().FullName!,
            Row = await ToRowAsync(serviceProvider, root)
        };

        foreach (var byType in attached.GroupBy(x => x.GetType()))
        {
            var rows = new BootstrapAttachedRows { Type = byType.Key.FullName!, LinkProperty = linkProperty! };

            foreach (var entity in byType)
            {
                rows.Rows.Add(await ToRowAsync(serviceProvider, entity));
            }

            group.Attached.Add(rows);
        }

        return group;
    }

    /// <summary>Hazır satırdan bağsız bir kök grup (ör. kutunun tanımadığı bir tip).</summary>
    public static BootstrapRootGroup Root(string typeName, BootstrapRow row) => new() { Type = typeName, Row = row };

    /// <summary>Grupları akış biçiminde yazar ve bölüm içeriği gibi gzip ile sıkıştırır.</summary>
    public static async Task<byte[]> CompressAsync(IEnumerable<BootstrapRootGroup> groups)
    {
        using var output = new MemoryStream();

        await using (var gzip = new GZipStream(output, CompressionLevel.Optimal, leaveOpen: true))
        {
            foreach (var group in groups)
            {
                await BootstrapRootGroupStream.WriteAsync(gzip, group);
            }
        }

        return output.ToArray();
    }

    /// <summary>Grupların kayıt sayısı: manifestteki bölüm sayısının karşılığı.</summary>
    public static long CountRecords(IEnumerable<BootstrapRootGroup> groups) => groups.Sum(x => x.CountRecords());

    private static async Task<BootstrapRow> ToRowAsync(IServiceProvider serviceProvider, object entity)
    {
        var dbContext = await BootstrapDbContextResolver.GetDbContextAsync(serviceProvider, entity.GetType());

        return BootstrapRowSerializer.ToRow(dbContext.Entry(entity));
    }
}
