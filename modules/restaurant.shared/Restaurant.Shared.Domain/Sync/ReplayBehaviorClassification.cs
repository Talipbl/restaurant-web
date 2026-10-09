using System;
using System.Linq;
using Volo.Abp.EventBus;

namespace Restaurant.Shared.Sync;

/// <summary>
/// Uygulamanın her yerel olay işleyicisi, veri yeniden kurulurken (replay, başlangıç paketi, bulutta
/// yansıtma) çalışıp çalışmayacağını <see cref="ReplayBehaviorAttribute"/> ile söylemek zorundadır.
/// Sınıflanmamış işleyici uygulamayı açtırmaz.
/// </summary>
public static class ReplayBehaviorClassification
{
    public static bool IsRestaurantLocalEventHandler(Type type) =>
        type.Namespace?.StartsWith("Restaurant.", StringComparison.Ordinal) == true &&
        type.GetInterfaces().Any(i => i.IsGenericType && i.GetGenericTypeDefinition() == typeof(ILocalEventHandler<>));

    public static void EnsureClassified(Type type)
    {
        if (!Attribute.IsDefined(type, typeof(ReplayBehaviorAttribute)))
        {
            throw new InvalidOperationException($"Replay davranışı sınıflandırılmamış: {type.FullName}");
        }
    }
}
