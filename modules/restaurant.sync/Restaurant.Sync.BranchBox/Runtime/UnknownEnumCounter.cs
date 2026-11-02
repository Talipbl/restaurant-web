using Microsoft.EntityFrameworkCore.Metadata;
using Restaurant.Sync.Bootstrap;
using System;
using System.Collections;
using System.Collections.Concurrent;
using System.Linq;
using System.Reflection;

namespace Restaurant.Sync.Runtime;

/// <summary>
/// Kutunun tanımadığı enum değeri taşıyan kaydı bulur. Daha yeni bulut kutunun bilmediği bir enum
/// değeri gönderebilir; kutu kaydı değeri olduğu gibi yazar ve bu sayıyı raporlar.
/// <c>[Flags]</c> enum'da tanımlı bitlerin birleşimi tanımlıdır; kutunun bilmediği bir bit tanımsızdır.
/// </summary>
public static class UnknownEnumCounter
{
    private static readonly ConcurrentDictionary<Type, PropertyInfo[]> DtoProperties = new();
    private static readonly ConcurrentDictionary<Type, long> FlagMasks = new();

    /// <summary>Satırda ya da owned çocuklarında tanımsız enum değeri var mı.</summary>
    public static bool RowHasUnknownEnum(IEntityType entityType, BootstrapRow row)
    {
        foreach (var property in entityType.GetProperties())
        {
            if (!row.Values.TryGetValue(property.Name, out var element))
            {
                continue;
            }

            var enumType = Nullable.GetUnderlyingType(property.ClrType) ?? property.ClrType;

            if (!enumType.IsEnum)
            {
                continue;
            }

            var value = BootstrapRowSerializer.ReadValue(property, element);

            if (value != null && !IsDefined(enumType, value))
            {
                return true;
            }
        }

        foreach (var (navigationName, children) in row.Owned)
        {
            var target = entityType.FindNavigation(navigationName)?.TargetEntityType;

            if (target == null)
            {
                continue;
            }

            if (children.Any(child => RowHasUnknownEnum(target, child)))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>DTO ağacında (alt listeler dâhil) tanımsız enum değeri var mı.</summary>
    public static bool DtoHasUnknownEnum(object? dto)
    {
        if (dto == null)
        {
            return false;
        }

        var type = dto.GetType();

        if (type.IsEnum)
        {
            return !IsDefined(type, dto);
        }

        if (dto is string || type.IsValueType)
        {
            return false;
        }

        if (dto is IEnumerable items)
        {
            return items.Cast<object?>().Any(DtoHasUnknownEnum);
        }

        // BCL tiplerinin içine inilmez; yalnız bu çözümün kendi DTO'ları gezilir.
        if (type.Namespace == null || !type.Namespace.StartsWith("Restaurant.", StringComparison.Ordinal))
        {
            return false;
        }

        return PropertiesOf(type).Any(property => DtoHasUnknownEnum(property.GetValue(dto)));
    }

    /// <summary>Kök kayıtlardan kaçının (alt kayıtları dâhil) tanımsız enum değeri taşıdığı.</summary>
    public static int CountRecordsWithUnknownEnum(System.Collections.Generic.IEnumerable<object> records) =>
        records.Count(DtoHasUnknownEnum);

    public static bool IsDefined(Type enumType, object value)
    {
        if (Enum.IsDefined(enumType, value))
        {
            return true;
        }

        if (!enumType.IsDefined(typeof(FlagsAttribute), inherit: false))
        {
            return false;
        }

        var mask = FlagMasks.GetOrAdd(enumType, type =>
            Enum.GetValues(type).Cast<object>().Aggregate(0L, (current, member) => current | Convert.ToInt64(member)));

        return (Convert.ToInt64(value) & ~mask) == 0;
    }

    private static PropertyInfo[] PropertiesOf(Type type) =>
        DtoProperties.GetOrAdd(type, t => t
            .GetProperties(BindingFlags.Public | BindingFlags.Instance)
            .Where(p => p.CanRead && p.GetIndexParameters().Length == 0)
            .ToArray());
}
