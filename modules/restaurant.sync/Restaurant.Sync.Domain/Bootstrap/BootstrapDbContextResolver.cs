using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using System;
using System.Collections.Concurrent;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using Volo.Abp.Domain.Repositories;
using Volo.Abp.Domain.Repositories.EntityFrameworkCore;

namespace Restaurant.Sync.Bootstrap;

/// <summary>
/// bkz. REST-319 - bir entity tipinin yaşadığı <see cref="DbContext"/>'i bulur.
///
/// <para>
/// Bulutta ve kutuda bütün modül context'leri <c>WebDbContext</c>'e yönlendirilir; test
/// host'larında ise her modülün ayrı context'i vardır. Tipi hangi context'in tanıdığını elle
/// eşlemek yerine tipin kendi repository'sine sorulur — ABP bu eşlemeyi zaten biliyor
/// (bkz. CLAUDE.md → framework'ü yeniden yazma).
/// </para>
///
/// <para>
/// Yalnız <b>aggregate root</b>'lar için çalışır; owned tiplerin repository'si yoktur ve
/// zaten kökleriyle birlikte okunup yazılırlar.
/// </para>
/// </summary>
public static class BootstrapDbContextResolver
{
    private static readonly ConcurrentDictionary<Type, MethodInfo> GetDbContextMethods = new();

    public static async Task<DbContext> GetDbContextAsync(IServiceProvider serviceProvider, Type entityType)
    {
        var repository = serviceProvider.GetService(typeof(IRepository<>).MakeGenericType(entityType))
                         ?? FindReadOnlyRepository(serviceProvider, entityType)
                         ?? throw new InvalidOperationException(
                             $"'{entityType.FullName}' için repository kayıtlı değil; bootstrap tipin DbContext'ini bulamıyor.");

        var method = GetDbContextMethods.GetOrAdd(entityType, type =>
            typeof(IEfCoreRepository<>).MakeGenericType(type)
                .GetMethod("GetDbContextAsync")
            ?? throw new InvalidOperationException(
                $"'{type.FullName}' için EF Core repository'si çözülemedi; bootstrap yalnız EF ile çalışır."));

        var task = (Task<DbContext>)method.Invoke(repository, null)!;

        return await task;
    }

    /// <summary>
    /// Yazılabilir repository'si BİLEREK kaydedilmemiş tipler için (ör. <c>Payment</c>: tek yazma
    /// yolu <c>Order.AddPayment</c>, bkz. REST-217) salt-okunur repository. Buradan yalnız
    /// DbContext alınır; bootstrap domain'i atlayan bir kopya olduğu için yazımı zaten DbContext
    /// üzerinden yapar — domain kodu için yazılabilir bir yol açılmıyor.
    /// </summary>
    private static object? FindReadOnlyRepository(IServiceProvider serviceProvider, Type entityType)
    {
        var keyType = entityType.GetInterfaces()
            .FirstOrDefault(i => i.IsGenericType && i.GetGenericTypeDefinition() == typeof(Volo.Abp.Domain.Entities.IEntity<>))
            ?.GetGenericArguments()[0];

        return keyType == null
            ? null
            : serviceProvider.GetService(typeof(IReadOnlyRepository<,>).MakeGenericType(entityType, keyType));
    }

    /// <summary>Paketteki tip adını (<c>Type.FullName</c>) yüklü derlemelerde çözer.</summary>
    public static Type? ResolveType(string fullName)
    {
        return TypeCache.GetOrAdd(fullName, name =>
            AppDomain.CurrentDomain.GetAssemblies()
                .Select(a => a.GetType(name, throwOnError: false))
                .FirstOrDefault(t => t != null));
    }

    private static readonly ConcurrentDictionary<string, Type?> TypeCache = new(StringComparer.Ordinal);
}
