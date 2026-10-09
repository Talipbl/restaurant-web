using System;
using System.Collections.Generic;
using System.Linq;

namespace Restaurant.Sync.Events;

/// <summary>
/// Komut yolunda kutu işlemlerinin bildirdiği aggregate tipinden olay tipine eşleme. Kutunun
/// yazdığı her aggregate'in bir olay tipi olmak zorundadır; olmayan tip ya burada açık bir
/// gerekçeyle istisna olarak durur ya da liste testi kırılır.
/// </summary>
public static class SyncEventCommandMap
{
    /// <summary>Komut adı olay tipi adından farklı olan aggregate'ler.</summary>
    public static IReadOnlyDictionary<string, string> Renamed { get; } = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        // Toplu stok hareketi komutu tek tek stok hareketi satırları yazar; olay satır başınadır.
        ["StockTransactionBatch"] = SyncEventTypes.StockTransaction
    };

    /// <summary>Kutunun yazdığı ama olay olarak akmayan aggregate'ler ve gerekçeleri.</summary>
    public static IReadOnlyDictionary<string, string> Exceptions { get; } = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        ["PurchaseOrder"] =
            "Satınalma siparişinin yazma otoritesi duruma göre değişir: gönderilene kadar bulut, " +
            "gönderildikten sonra şube yazar. Kutunun yazdığı işlemler komut yoluyla akmaya devam eder; " +
            "olay olarak nasıl akacağı ayrıca kararlaştırılacak."
    };

    /// <summary>Aggregate tipinin olay tipi; istisna ya da eşlenmemişse <c>null</c>.</summary>
    public static string? FindEventType(string commandAggregateType)
    {
        if (Renamed.TryGetValue(commandAggregateType, out var renamed))
        {
            return renamed;
        }

        return SyncEventTypes.Aggregates.ContainsKey(commandAggregateType) ? commandAggregateType : null;
    }

    /// <summary>Ne olay tipine eşlenen ne de istisna olan aggregate tipleri.</summary>
    public static IReadOnlyList<string> FindUnmapped(IEnumerable<string> commandAggregateTypes)
    {
        return commandAggregateTypes
            .Distinct(StringComparer.Ordinal)
            .Where(type => FindEventType(type) == null && !Exceptions.ContainsKey(type))
            .OrderBy(type => type, StringComparer.Ordinal)
            .ToList();
    }
}
