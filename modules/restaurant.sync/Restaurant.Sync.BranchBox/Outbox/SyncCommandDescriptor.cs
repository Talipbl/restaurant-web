using Restaurant.Shared.Sync;
using System;
using System.Collections.Generic;
using System.Collections;
using System.Reflection;
using System.Text.Json;
using System.Threading;
using Volo.Abp;
using Volo.Abp.DependencyInjection;
using Volo.Abp.DynamicProxy;

namespace Restaurant.Sync.Outbox;

public interface ISyncCommandDescriptor
{
    SyncCommandDescription Describe(IAbpMethodInvocation invocation, SyncCommandAttribute attribute, long previousCommittedSeq);
}

public sealed record SyncCommandDescription(
    Guid AggregateId,
    DateTime? CatalogVersion,
    string PayloadJson);

/// <summary>
/// Attribute metadata'sını sürümlü, parametre adlarını koruyan bir çağrı sözleşmesine çevirir.
/// Dönüş DTO'su, bulutta aynı olgusal sonucun oluştuğunu doğrulamak ve veritabanı üretimli
/// satır kimliklerini eşlemek için payload'a donmuş sonuç olarak yazılır.
/// </summary>
public class SyncCommandDescriptor : ISyncCommandDescriptor, ITransientDependency
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    public SyncCommandDescription Describe(IAbpMethodInvocation invocation, SyncCommandAttribute attribute, long previousCommittedSeq)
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

        var isCreate = attribute.CreatesAggregate;
        var expectedVersion = isCreate ? 0 : ReadProperty(invocation.ReturnValue, "OwnershipVersion") is long version ? version : 1;
        var payload = new Restaurant.Sync.Dtos.SyncInvocationPayload(
            arguments,
            JsonSerializer.SerializeToElement(invocation.ReturnValue, JsonOptions),
            previousCommittedSeq,
            expectedVersion,
            ReplayContext.CapturedAttachmentsSnapshot);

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
        if (value is IEnumerable enumerable && value is not string)
        {
            foreach (var item in enumerable)
            {
                return ReadGuidProperty(item, propertyName);
            }
            return null;
        }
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
