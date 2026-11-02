using Restaurant.Sync.Bootstrap.Payloads;
using System.Collections.Generic;
using System.IO;
using System.Runtime.CompilerServices;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Volo.Abp;

namespace Restaurant.Sync.Bootstrap;

/// <summary>
/// Kök grupların tel biçimi: her satır tek bir <see cref="BootstrapRootGroup"/> JSON nesnesidir,
/// satırlar <c>\n</c> ile ayrılır.
///
/// <para>
/// Bölüm bu biçimde bellekte bütün olarak tutulmadan yazılır ve okunur: kutu bir partiyi okuyup yazar,
/// sonra sonrakine geçer. JSON girintisiz yazıldığı ve metin içindeki satır sonları kaçışlandığı için
/// bir nesne hiçbir zaman iki satıra bölünmez. Ayarlar <see cref="BootstrapJson.Options"/>: aynı
/// gruplar her üretimde aynı baytları verir.
/// </para>
/// </summary>
public static class BootstrapRootGroupStream
{
    private const byte LineSeparator = (byte)'\n';

    public static async Task WriteAsync(Stream stream, BootstrapRootGroup group, CancellationToken cancellationToken = default)
    {
        await JsonSerializer.SerializeAsync(stream, group, BootstrapJson.Options, cancellationToken);
        stream.WriteByte(LineSeparator);
    }

    /// <summary>
    /// Açılmış akıştan grupları sırayla okur. Çözülemeyen satır bozuk içerik sayılır ve
    /// <see cref="SyncErrorCodes.BootstrapHashMismatch"/> verir: özeti tutmuş bir bölümde bu ancak
    /// iki tarafın biçimi ayrıştığında olur.
    /// </summary>
    public static async IAsyncEnumerable<BootstrapRootGroup> ReadAsync(
        Stream stream,
        string sectionName,
        [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        using var reader = new StreamReader(stream, new UTF8Encoding(false), detectEncodingFromByteOrderMarks: false, leaveOpen: true);
        var lineNumber = 0L;

        while (await reader.ReadLineAsync(cancellationToken) is { } line)
        {
            lineNumber++;

            yield return Parse(line, sectionName, lineNumber);
        }
    }

    private static BootstrapRootGroup Parse(string line, string sectionName, long lineNumber)
    {
        BootstrapRootGroup? group;

        try
        {
            group = JsonSerializer.Deserialize<BootstrapRootGroup>(line, BootstrapJson.Options);
        }
        catch (JsonException)
        {
            group = null;
        }

        if (group == null || string.IsNullOrEmpty(group.Type) || group.Row == null)
        {
            throw new BusinessException(SyncErrorCodes.BootstrapHashMismatch)
                .WithData("Section", sectionName)
                .WithData("Line", lineNumber);
        }

        return group;
    }
}
