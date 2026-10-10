using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Text.Json;
using System.Threading.Tasks;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.AspNetCore.Authorization;
using Restaurant.Inventory.Services;
using Restaurant.Shared.Organizations;
using Restaurant.Shared.Sync;
using Restaurant.Sync.Dtos;
using Volo.Abp;
using Volo.Abp.DependencyInjection;
using Volo.Abp.Security.Claims;

namespace Restaurant.Sync.Replay;

/// <summary>İstemcinin gönderdiği CLR tipi veya metot adı hiçbir zaman çözülmez.</summary>
public class SyncReplayRegistry : ISingletonDependency
{
    public static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);
    private readonly Dictionary<string, Entry> _entries = new(StringComparer.Ordinal);
    public int SupportedCommandCount => _entries.Count;
    public IReadOnlyCollection<string> SupportedCommandNames => _entries.Keys;
    public IReadOnlyCollection<string> SupportedPolicies => _entries.Values.Select(x => x.Policy).ToArray();

    public SyncReplayRegistry()
    {
        foreach (var type in new[]
        {
            typeof(CashSessionAppService), typeof(BusinessDayAppService),
            typeof(GoodsReceiptAppService), typeof(StockCountAppService),
            typeof(ProductionOrderAppService), typeof(SupplierReturnAppService), typeof(StockTransferAppService),
            typeof(StockTransactionAppService), typeof(PurchaseOrderAppService)
        })
        foreach (var method in type.GetMethods())
        {
            var attribute = method.GetCustomAttribute<SyncCommandAttribute>();
            if (attribute == null) continue;
            var contract = type.GetInterfaces().Single(i => i.Name == "I" + type.Name);
            var contractMethod = contract.GetMethod(method.Name, method.GetParameters().Select(p => p.ParameterType).ToArray())
                ?? throw new InvalidOperationException($"Replay sözleşmesi eksik: {method.Name}");
            var policy = method.GetCustomAttribute<AuthorizeAttribute>()?.Policy;
            if (string.IsNullOrWhiteSpace(policy))
                throw new InvalidOperationException($"Replay komutunun açık yetki politikası yok: {method.Name}");
            _entries.Add(attribute.CommandName, new Entry(contract, contractMethod, attribute, policy));
        }
    }

    public Entry Resolve(SubmitSyncCommandDto input)
    {
        if (!_entries.TryGetValue(input.CommandName, out var entry) || input.PayloadVersion != 2 ||
            input.AggregateType != entry.Attribute.AggregateType)
            throw new BusinessException(SyncErrorCodes.ReplayUnsupportedCommand);
        return entry;
    }

    public async Task<JsonElement> ExecuteAsync(IServiceProvider services, SubmitSyncCommandDto input,
        SyncInvocationPayload payload)
    {
        var entry = Resolve(input);
        var authorization = await services.GetRequiredService<IAuthorizationService>().AuthorizeAsync(
            services.GetRequiredService<ICurrentPrincipalAccessor>().Principal!, null, entry.Policy);
        if (!authorization.Succeeded) throw new Volo.Abp.Authorization.AbpAuthorizationException();
        var parameters = entry.Method.GetParameters();
        if (payload.Arguments.Count != parameters.Length)
            throw new BusinessException(SyncErrorCodes.ReplayInvalidPayload);
        var args = parameters.Select(p =>
        {
            if (!payload.Arguments.TryGetValue(p.Name!, out var json))
                throw new BusinessException(SyncErrorCodes.ReplayInvalidPayload);
            if (p.Name == entry.Attribute.AggregateIdArgumentName && p.ParameterType == typeof(Guid)
                && json.GetGuid() != input.AggregateId)
                throw new BusinessException(SyncErrorCodes.ReplayInvalidPayload);
            return json.Deserialize(p.ParameterType, JsonOptions);
        }).ToArray();

        // Arayüz proxy'si ABP validation/authorization/UoW interceptor'larını korur.
        Task task;
        try { task = (Task)entry.Method.Invoke(services.GetRequiredService(entry.Contract), args)!; }
        catch (TargetInvocationException ex) when (ex.InnerException != null)
        { System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(ex.InnerException).Throw(); throw; }
        await task;
        return JsonSerializer.SerializeToElement(task.GetType().GetProperty("Result")!.GetValue(task), JsonOptions);
    }

    public static void ValidateResult(JsonElement source, JsonElement target)
    {
        if (source.ValueKind == JsonValueKind.Array)
        {
            if (target.ValueKind != JsonValueKind.Array || source.GetArrayLength() != target.GetArrayLength())
                throw new BusinessException(SyncErrorCodes.ReplayResultMismatch);
            var targetItems = target.EnumerateArray().ToArray();
            var index = 0;
            foreach (var sourceItem in source.EnumerateArray())
            {
                var targetItem = targetItems[index++];
                foreach (var field in new[]
                {
                    "ingredientId", "ingredientName", "quantity", "type", "referenceNumber",
                    "notes", "unitCost", "batchNumber", "expirationDate"
                })
                    Compare(sourceItem, targetItem, field);
            }
            return;
        }

        foreach (var field in new[] { "id", "status",
            "organizationUnitId", "ownerOrganizationUnitId", "ownershipAcquiredAt", "ownershipVersion", "creationTime",
            "cashierUserId", "openingFloat", "openedAt", "openedByUserId", "closedAt", "closedByUserId", "expectedCash", "countedCash",
            "difference", "businessDate", "type", "amount", "description", "cashSessionId", "paymentBreakdown",
            "documentNumber", "receiptDate", "countNumber", "countType", "startDate", "completionDate",
            "productionNumber", "productionDate", "targetQuantity", "actualQuantity", "transferNumber",
            "sourceOrganizationUnitId", "destinationOrganizationUnitId", "sentTime", "receivedTime", "returnDate" })
            Compare(source, target, field);
    }

    private static void Compare(JsonElement source, JsonElement target, string field)
    {
        if (!source.TryGetProperty(field, out var expected)) return;
        if (!target.TryGetProperty(field, out var actual))
            throw new BusinessException(SyncErrorCodes.ReplayResultMismatch).WithData("Field", field);
        // Duvar saati karşılaştırılır (DateTimeOffset.DateTime): kutu ve bulut aynı anı aynı saatle,
        // farklı ekle (Z / +03:00 / eksiz) yazabilir. TryGetDateTime eki MAKİNENİN saat dilimine
        // çevirirdi; bulut UTC'de çalışsa aynı an 3 saat farklı okunurdu.
        if (IsDateTimeField(field) && expected.ValueKind == JsonValueKind.String &&
            actual.ValueKind == JsonValueKind.String && expected.TryGetDateTimeOffset(out var expectedTime) &&
            actual.TryGetDateTimeOffset(out var actualTime) && expectedTime.DateTime.Ticks == actualTime.DateTime.Ticks)
            return;
        if (!JsonElement.DeepEquals(expected, actual))
            throw new BusinessException(SyncErrorCodes.ReplayResultMismatch).WithData("Field", field);
    }

    private static bool IsDateTimeField(string field) => field is
        "ownershipAcquiredAt" or "creationTime" or "openedAt" or "closedAt";

    public sealed record Entry(Type Contract, MethodInfo Method, SyncCommandAttribute Attribute, string Policy);
}
