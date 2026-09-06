using Restaurant.Shared.Sync;
using System;
using System.Collections.Generic;
using System.Reflection;
using System.Text.Json;
using System.Threading;
using Volo.Abp;
using Volo.Abp.DependencyInjection;
using Volo.Abp.DynamicProxy;

namespace Restaurant.Sync.Outbox;

public interface ISyncCommandDescriptor
{
    SyncCommandDescription Describe(IAbpMethodInvocation invocation, SyncCommandAttribute attribute);
}

public sealed record SyncCommandDescription(
    Guid AggregateId,
    DateTime? CatalogVersion,
    string PayloadJson);

/// <summary>
/// Attribute metadata'sını sürümlü, parametre adlarını koruyan bir çağrı sözleşmesine çevirir.
/// Dönüş DTO'su payload'a yazılmaz; yalnız create kimliği ve katalog sürümü için okunur.
/// </summary>
public class SyncCommandDescriptor : ISyncCommandDescriptor, ITransientDependency
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    public SyncCommandDescription Describe(IAbpMethodInvocation invocation, SyncCommandAttribute attribute)
    {
        var aggregateId = attribute.AggregateIdFromResult
            ? ReadGuidProperty(invocation.ReturnValue, "Id")
            : ReadGuidArgument(invocation, attribute.AggregateIdArgumentName);

        if (!aggregateId.HasValue || aggregateId == Guid.Empty)
        {
            throw new BusinessException(SyncErrorCodes.CommandAggregateIdMissing)
                .WithData("Service", invocation.Method.DeclaringType?.FullName ?? "Unknown")
                .WithData("Method", invocation.Method.Name)
                .WithData("Argument", attribute.AggregateIdArgumentName);
        }

        var catalogVersion = ReadDateTimeProperty(invocation.ReturnValue, "CatalogVersion");
        var arguments = new Dictionary<string, JsonElement>(StringComparer.Ordinal);

        foreach (var pair in invocation.ArgumentsDictionary)
        {
            if (pair.Value is CancellationToken)
            {
                continue;
            }

            arguments[pair.Key] = pair.Value == null
                ? JsonSerializer.SerializeToElement<object?>(null, JsonOptions)
                : JsonSerializer.SerializeToElement(pair.Value, pair.Value.GetType(), JsonOptions);
        }

        var payload = new SyncInvocationPayloadV1(
            invocation.Method.DeclaringType?.FullName ?? invocation.TargetObject?.GetType().FullName ?? "Unknown",
            invocation.Method.Name,
            arguments);

        return new SyncCommandDescription(
            aggregateId.Value,
            catalogVersion,
            JsonSerializer.Serialize(payload, JsonOptions));
    }

    private static Guid? ReadGuidArgument(IAbpMethodInvocation invocation, string name)
    {
        return invocation.ArgumentsDictionary.TryGetValue(name, out var value) && value is Guid id
            ? id
            : null;
    }

    private static Guid? ReadGuidProperty(object? value, string propertyName)
    {
        var propertyValue = ReadProperty(value, propertyName);
        return propertyValue is Guid id ? id : null;
    }

    private static DateTime? ReadDateTimeProperty(object? value, string propertyName)
    {
        var propertyValue = ReadProperty(value, propertyName);
        return propertyValue is DateTime dateTime ? dateTime : null;
    }

    private static object? ReadProperty(object? value, string propertyName)
    {
        return value?.GetType()
            .GetProperty(propertyName, BindingFlags.Instance | BindingFlags.Public)
            ?.GetValue(value);
    }
}

public sealed record SyncInvocationPayloadV1(
    string Service,
    string Method,
    IReadOnlyDictionary<string, JsonElement> Arguments);
