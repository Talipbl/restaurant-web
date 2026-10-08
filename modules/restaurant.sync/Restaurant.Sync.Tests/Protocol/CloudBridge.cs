using Microsoft.Extensions.DependencyInjection;
using System;
using System.Text.Json;
using System.Threading.Tasks;
using Volo.Abp.Uow;

namespace Restaurant.Sync.Tests.Protocol;

/// <summary>
/// Kutu istemcisini aynı test host'undaki bulut servisine bağlayan köprülerin ortak yardımcısı.
/// İstek ve yanıt JSON'dan geçirilir: tel üzerindeki sözleşme (alan adları, sürüm alanı) gerçekteki gibi sınanır.
/// </summary>
internal static class CloudBridge
{
    private static readonly JsonSerializerOptions Wire = new(JsonSerializerDefaults.Web);

    public static async Task<TResponse> CallAsync<TService, TRequest, TResponse>(
        IServiceScopeFactory scopeFactory,
        TRequest request,
        Func<TService, TRequest, Task<TResponse>> call)
        where TService : notnull
    {
        var onTheWire = JsonSerializer.Deserialize<TRequest>(JsonSerializer.Serialize(request, Wire), Wire)!;

        using var scope = scopeFactory.CreateScope();
        using var uow = scope.ServiceProvider.GetRequiredService<IUnitOfWorkManager>()
            .Begin(requiresNew: true, isTransactional: true);
        var response = await call(scope.ServiceProvider.GetRequiredService<TService>(), onTheWire);
        await uow.CompleteAsync();

        return JsonSerializer.Deserialize<TResponse>(JsonSerializer.Serialize(response, Wire), Wire)!;
    }
}
