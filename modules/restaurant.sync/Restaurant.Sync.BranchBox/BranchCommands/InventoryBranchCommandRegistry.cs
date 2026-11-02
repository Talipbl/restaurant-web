using Microsoft.Extensions.DependencyInjection;
using Restaurant.Inventory.Services;
using Restaurant.Sync.Dtos;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Text.Json;
using System.Threading.Tasks;
using Volo.Abp;
using Volo.Abp.DependencyInjection;

namespace Restaurant.Sync.BranchCommands;

/// <summary>Payload'dan CLR tipi çözmeden yalnız açıkça kayıtlı envanter işlemlerini çalıştırır.</summary>
public class InventoryBranchCommandRegistry : ISingletonDependency
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);
    private readonly IReadOnlyDictionary<string, Entry> _entries;

    public InventoryBranchCommandRegistry()
    {
        _entries = new Dictionary<string, Entry>(StringComparer.Ordinal)
        {
            [InventoryBranchCommandNames.CreateGoodsReceipt] = Entry.For<IGoodsReceiptAppService>(nameof(IGoodsReceiptAppService.CreateAsync)),
            [InventoryBranchCommandNames.CreateStockCount] = Entry.For<IStockCountAppService>(nameof(IStockCountAppService.CreateAsync)),
            [InventoryBranchCommandNames.StartStockCount] = Entry.For<IStockCountAppService>(nameof(IStockCountAppService.StartAsync)),
            [InventoryBranchCommandNames.SetStockCountLine] = Entry.For<IStockCountAppService>(nameof(IStockCountAppService.SetLineActualQuantityAsync)),
            [InventoryBranchCommandNames.ApproveStockCount] = Entry.For<IStockCountAppService>(nameof(IStockCountAppService.ApproveAsync)),
            [InventoryBranchCommandNames.CancelStockCount] = Entry.For<IStockCountAppService>(nameof(IStockCountAppService.CancelAsync)),
            [InventoryBranchCommandNames.CreateProductionOrder] = Entry.For<IProductionOrderAppService>(nameof(IProductionOrderAppService.CreateAsync)),
            [InventoryBranchCommandNames.CreateStockTransaction] = Entry.For<IStockTransactionAppService>(nameof(IStockTransactionAppService.CreateAsync)),
            [InventoryBranchCommandNames.CreateSupplierReturn] = Entry.For<ISupplierReturnAppService>(nameof(ISupplierReturnAppService.CreateAsync)),
            [InventoryBranchCommandNames.CreateStockTransfer] = Entry.For<IStockTransferAppService>(nameof(IStockTransferAppService.CreateAsync)),
            [InventoryBranchCommandNames.SendStockTransfer] = Entry.For<IStockTransferAppService>(nameof(IStockTransferAppService.SendAsync)),
            [InventoryBranchCommandNames.ReceiveStockTransfer] = Entry.For<IStockTransferAppService>(nameof(IStockTransferAppService.ReceiveAsync)),
            [InventoryBranchCommandNames.CancelStockTransfer] = Entry.For<IStockTransferAppService>(nameof(IStockTransferAppService.CancelAsync)),
            [InventoryBranchCommandNames.ClosePurchaseOrder] = Entry.For<IPurchaseOrderAppService>(nameof(IPurchaseOrderAppService.CloseAsync)),
            [InventoryBranchCommandNames.CancelPurchaseOrder] = Entry.For<IPurchaseOrderAppService>(nameof(IPurchaseOrderAppService.CancelAsync))
        };
    }

    public async Task ExecuteAsync(IServiceProvider services, BranchCommandEnvelopeDto command)
    {
        if (!_entries.TryGetValue(command.CommandName, out var entry) ||
            command.PayloadVersion != BranchCommandConsts.ProtocolVersion)
            throw new BusinessException(SyncErrorCodes.BranchCommandUnsupported);

        BranchCommandInvocationDto payload;
        try
        {
            payload = JsonSerializer.Deserialize<BranchCommandInvocationDto>(command.PayloadJson, JsonOptions)
                ?? throw new JsonException();
        }
        catch (JsonException)
        {
            throw new BusinessException(SyncErrorCodes.BranchCommandInvalidPayload);
        }

        var parameters = entry.Method.GetParameters();
        if (payload.Arguments.Count != parameters.Length)
            throw new BusinessException(SyncErrorCodes.BranchCommandInvalidPayload);

        object?[] arguments;
        try
        {
            arguments = parameters.Select(parameter =>
            {
                if (!payload.Arguments.TryGetValue(parameter.Name!, out var value))
                    throw new JsonException();
                return value.Deserialize(parameter.ParameterType, JsonOptions);
            }).ToArray();
        }
        catch (JsonException)
        {
            throw new BusinessException(SyncErrorCodes.BranchCommandInvalidPayload);
        }

        Task task;
        try
        {
            task = (Task)entry.Method.Invoke(services.GetRequiredService(entry.Contract), arguments)!;
        }
        catch (TargetInvocationException exception) when (exception.InnerException != null)
        {
            System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(exception.InnerException).Throw();
            throw;
        }
        await task;
    }

    private sealed record Entry(Type Contract, MethodInfo Method)
    {
        public static Entry For<T>(string methodName)
        {
            var methods = typeof(T).GetMethods().Where(x => x.Name == methodName).ToList();
            if (methods.Count != 1)
                throw new InvalidOperationException($"{typeof(T).Name}.{methodName} tekil bir sözleşme metodu olmalıdır.");
            return new Entry(typeof(T), methods[0]);
        }
    }
}
