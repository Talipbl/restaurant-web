using System;

namespace Restaurant.Shared.Sync;

/// <summary>
/// Şube kutusunda çalışan bir uygulama servisi mutasyonunun buluta taşınacak komut niyeti
/// ürettiğini belirtir. Attribute yalnızca sözleşmeyi tanımlar; outbox yazımı Sync modülünün
/// BranchBox interceptor'ı tarafından yapılır.
/// </summary>
[AttributeUsage(AttributeTargets.Method, AllowMultiple = false, Inherited = true)]
public sealed class SyncCommandAttribute : Attribute
{
    public SyncCommandAttribute(string commandName, string aggregateType)
    {
        CommandName = commandName;
        AggregateType = aggregateType;
    }

    public string CommandName { get; }

    public string AggregateType { get; }

    /// <summary>Aggregate kimliğini taşıyan metot argümanı. Varsayılan sipariş mutasyonlarındaki <c>id</c>'dir.</summary>
    public string AggregateIdArgumentName { get; set; } = "id";

    /// <summary>Create gibi kimliği dönüş DTO'sundan alan komutlarda kullanılır.</summary>
    public bool AggregateIdFromResult { get; set; }

    /// <summary>Komut payload sözleşmesinin sürümü. Eski kutu komutlarının yeni bulutta okunabilmesini sağlar.</summary>
    public int PayloadVersion { get; set; } = 1;
}
