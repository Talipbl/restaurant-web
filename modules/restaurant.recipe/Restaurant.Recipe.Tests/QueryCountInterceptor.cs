using System.Data.Common;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace Restaurant.Recipes.Tests;

/// <summary>
/// REST-75: N+1 regresyon testleri için - bu bağlantıya bağlı DbContext'lerin çalıştırdığı
/// SELECT sorgusu sayısını sayar. Birden fazla DbContext (Recipe/Product/Inventory/Shared)
/// aynı paylaşılan SQLite bağlantısını kullandığından, tek bir örnek TÜM modüllerdeki sorguları
/// toplu olarak sayabilmek için hepsine AddInterceptors ile eklenir.
/// </summary>
public class QueryCountInterceptor : DbCommandInterceptor
{
    public int Count { get; private set; }

    public void Reset()
    {
        Count = 0;
    }

    public override InterceptionResult<DbDataReader> ReaderExecuting(
        DbCommand command,
        CommandEventData eventData,
        InterceptionResult<DbDataReader> result)
    {
        Count++;
        return base.ReaderExecuting(command, eventData, result);
    }

    public override ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(
        DbCommand command,
        CommandEventData eventData,
        InterceptionResult<DbDataReader> result,
        CancellationToken cancellationToken = default)
    {
        Count++;
        return base.ReaderExecutingAsync(command, eventData, result, cancellationToken);
    }
}
