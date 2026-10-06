using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace Restaurant.Sync.Bootstrap;

/// <summary>
/// Veritabanının ürettiği int kimlikleri koruyarak yazmak.
///
/// <para>
/// <c>OrderLine.Id</c> identity sütununun bulut değeri korunur, çünkü replay'in satır eşlemesi ve
/// <c>VoidLineAsync(lineId)</c> ona başvurur; SQL Server bunu ancak <c>IDENTITY_INSERT</c> açıkken kabul eder.
/// </para>
///
/// <para>
/// <b>Kural genel yazım yolundadır:</b> identity tablosu EF metadata'sından bulunur. SQL Server bir
/// oturumda yalnız <b>bir</b> tabloda <c>IDENTITY_INSERT</c> açabildiği için bir kök tipin ağacında
/// ikinci identity tablosu tasarım hatasıdır; burada istisnayla, mimari testte de yakalanır.
/// </para>
///
/// <para>
/// <b>Reseed:</b> <c>DBCC CHECKIDENT (…, RESEED)</c> sayacı en az en büyük değere çeker. Atlanırsa
/// kutunun kendi açtığı ilk satır buluttan gelen kimlikle çakışır ve ilk siparişte PK ihlali çıkar.
/// </para>
/// </summary>
public static class BootstrapIdentityInsert
{
    private const string SqlServerProvider = "Microsoft.EntityFrameworkCore.SqlServer";

    /// <summary>
    /// Kök tipin (owned çocukları dâhil) identity anahtarlı tabloları, şema nitelikli ve
    /// köşeli parantezle tırnaklanmış olarak. Sağlayıcıdan bağımsız: yalnız model metadata'sı.
    /// </summary>
    public static IReadOnlyList<string> FindIdentityTables(IEntityType entityType)
    {
        var tables = new List<string>();
        Collect(entityType, tables);

        return tables.Distinct(StringComparer.Ordinal).ToList();
    }

    /// <summary>
    /// <paramref name="save"/>'i, gerekiyorsa <c>IDENTITY_INSERT</c> açıkken çalıştırır.
    /// SQL Server dışındaki sağlayıcılarda (SQLite test host'u) doğrudan çalıştırır — orada
    /// açık değerli integer anahtar zaten kabul edilir.
    /// </summary>
    public static async Task SaveAsync(
        DbContext dbContext,
        IEntityType entityType,
        Func<Task> save,
        CancellationToken cancellationToken = default)
    {
        if (!string.Equals(dbContext.Database.ProviderName, SqlServerProvider, StringComparison.Ordinal))
        {
            await save();
            return;
        }

        var tables = FindIdentityTables(entityType);

        if (tables.Count == 0)
        {
            await save();
            return;
        }

        if (tables.Count > 1)
        {
            throw new InvalidOperationException(
                $"{entityType.ClrType.Name} ağacında birden fazla identity tablosu var ({string.Join(", ", tables)}); " +
                "SQL Server bir oturumda yalnız bir tabloda IDENTITY_INSERT açık tutabilir.");
        }

        var table = tables[0];

        // IDENTITY_INSERT oturuma bağlı: SET ile INSERT'ler aynı bağlantıda koşmalı. Bootstrap
        // grubu transaction içinde çalıştığı için bağlantı zaten açık; açık değilse (işlemsiz
        // iş birimi) EF her komutta bağlantıyı açıp kapatır ve ayar kaybolurdu.
        await dbContext.Database.OpenConnectionAsync(cancellationToken);

        try
        {
            // Tablo adı EF metadata'sından geliyor, dışarıdan değil — ham SQL burada güvenli.
#pragma warning disable EF1002
            await dbContext.Database.ExecuteSqlRawAsync($"SET IDENTITY_INSERT {table} ON", cancellationToken);

            // Hata yolunda OFF denenmez: transaction geri alınır ve bağlantı havuza döndüğünde
            // oturum ayarları sıfırlanır; finally'de ikinci bir komut asıl istisnayı örterdi.
            await save();

            await dbContext.Database.ExecuteSqlRawAsync($"SET IDENTITY_INSERT {table} OFF", cancellationToken);
            await dbContext.Database.ExecuteSqlRawAsync($"DBCC CHECKIDENT (N'{table.Replace("'", "''")}', RESEED)", cancellationToken);
#pragma warning restore EF1002
        }
        finally
        {
            await dbContext.Database.CloseConnectionAsync();
        }
    }

    private static void Collect(IEntityType entityType, List<string> tables)
    {
        var key = entityType.FindPrimaryKey();

        if (key is { Properties.Count: 1 }
            && key.Properties[0] is { ValueGenerated: ValueGenerated.OnAdd } property
            && (property.ClrType == typeof(int) || property.ClrType == typeof(long)))
        {
            tables.Add(Quote(entityType.GetSchema(), entityType.GetTableName()!));
        }

        foreach (var navigation in entityType.GetNavigations().Where(n => n.TargetEntityType.IsOwned()))
        {
            Collect(navigation.TargetEntityType, tables);
        }
    }

    private static string Quote(string? schema, string table)
    {
        static string Bracket(string name) => "[" + name.Replace("]", "]]") + "]";

        return schema == null ? Bracket(table) : Bracket(schema) + "." + Bracket(table);
    }
}
