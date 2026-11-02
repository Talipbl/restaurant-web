using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Claims;
using System.Text.Json;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Restaurant.Devices.Entities;
using Restaurant.Devices.Services;
using Restaurant.Inventory;
using Restaurant.Inventory.Dtos.StockTransferDtos;
using Restaurant.Inventory.Entities;
using Restaurant.Inventory.Services;
using Restaurant.Shared.Authority;
using Restaurant.Shared.Data;
using Restaurant.Shared.Entities;
using Restaurant.Shared.Enums;
using Restaurant.Shared.Organizations;
using Restaurant.Sync.Configuration;
using Restaurant.Sync.Definition;
using Restaurant.Sync.Dtos;
using Restaurant.Sync.Entities;
using Restaurant.Sync.Events;
using Restaurant.Sync.Runtime;
using Restaurant.Sync.Services;
using Shouldly;
using Volo.Abp;
using Volo.Abp.Data;
using Volo.Abp.Domain.Repositories;
using Volo.Abp.Identity;
using Volo.Abp.MultiTenancy;
using Volo.Abp.Security.Claims;
using Volo.Abp.SettingManagement;
using Volo.Abp.Uow;
using Xunit;

namespace Restaurant.Sync.Tests.DefinitionSync;

/// <summary>
/// Transferin tanım kanalıyla kutulu şubelere inmesi ve iptalde kaynak stoğunu kaynak kutunun geri yüklemesi.
///
/// <para>
/// Test host'u tek veritabanıdır. Bulutun bir transfere yaptığı değişiklik önce satıra yazılır ve kanal
/// içeriği o hâlden üretilir; sonra satır kutunun hâline döndürülür ve içerik kutuya uygulanır. Kutu ile
/// bulutun stok kartı karşılaştırılırken kart, kutunun işlemlerinden önceki hâline döndürülür ve kutunun
/// olayları buluta verilir; olaylar kartı bulutta yeniden kurmak zorundadır.
/// </para>
/// </summary>
public class BranchTransferChannel_Tests : SyncIntegrationTestBase
{
    /// <summary>Olay zarfı kiracı ister; düzenek ve kutu işlemleri bu kiracıda çalışır.</summary>
    private readonly Guid _tenantId = Guid.NewGuid();

    /* Kanalın kutuya indirdiği transfer (R1, R2) */

    [Fact]
    public async Task Should_Show_Sent_Transfer_On_Destination_Box_When_Boxless_Source_Sends_It()
    {
        var destination = await ArrangeBoxedBranchAsync();
        var source = await ArrangeBoxlessBranchAsync();
        var definition = await ArrangeDefinitionAsync();
        var transferId = await InsertCloudSentTransferAsync(source, destination.BranchId, definition, quantity: 3m, unitCost: 7m);
        var snapshot = await ExportAsync(destination);
        await ForgetTransferAsync(transferId);

        await ApplyOnBoxAsync(destination, snapshot);

        var transfer = await ReadTransferAsync(transferId);
        transfer.ShouldNotBeNull();
        transfer.Status.ShouldBe(StockTransferStatus.Sent);
        transfer.Lines.Single().IngredientDefinitionId.ShouldBe(definition);
        transfer.Lines.Single().SentQuantity.ShouldBe(3m);
        transfer.Lines.Single().UnitCostAtSend.ShouldBe(7m);
    }

    [Fact]
    public async Task Should_Increase_Destination_Card_On_Box_And_Cloud_When_Destination_Box_Receives_Downlinked_Transfer()
    {
        var destination = await ArrangeBoxedBranchAsync();
        var source = await ArrangeBoxlessBranchAsync();
        var definition = await ArrangeDefinitionAsync();
        var transferId = await InsertCloudSentTransferAsync(source, destination.BranchId, definition, quantity: 3m, unitCost: 7m);
        var snapshot = await ExportAsync(destination);
        await ForgetTransferAsync(transferId);
        await ApplyOnBoxAsync(destination, snapshot);
        var lineId = (await ReadTransferAsync(transferId))!.Lines.Single().Id;

        await OnBoxAsync(destination, () => GetRequiredService<IStockTransferAppService>().ReceiveAsync(transferId,
            new ReceiveStockTransferDto { Lines = { new ReceiveStockTransferLineDto { LineId = lineId, ReceivedQuantity = 3m } } }));

        var boxCard = (await ReadCardAsync(destination.BranchId, definition))!;
        boxCard.CurrentStock.ShouldBe(3m);

        await ForgetBoxStockAsync(destination, definition, cloudView: null);
        await RestoreTransferStateAsync(transferId, StockTransferStatus.Sent);
        await IngestAsync(destination);

        (await ReadTransferAsync(transferId))!.Status.ShouldBe(StockTransferStatus.Received);
        var cloudCard = (await ReadCardAsync(destination.BranchId, definition))!;
        cloudCard.CurrentStock.ShouldBe(boxCard.CurrentStock);
        cloudCard.UnitCost.ShouldBe(boxCard.UnitCost);
    }

    [Fact]
    public async Task Should_Show_Received_Quantities_On_Source_Box_When_Boxless_Destination_Receives()
    {
        var source = await ArrangeBoxedBranchAsync();
        var destination = await ArrangeBoxlessBranchAsync();
        var definition = await ArrangeDefinitionAsync();
        await ArrangeCardAsync(source.BranchId, definition, quantity: 10m, unitCost: 5m);
        var transferId = await SendOnBoxAsync(source, destination, definition, quantity: 4m);
        await EditCloudTransferAsync(transferId, t => t.Receive(Guid.NewGuid(), Now, t.Lines.ToDictionary(x => x.Id, _ => 3.5m)));
        var snapshot = await ExportAsync(source);
        await RestoreTransferStateAsync(transferId, StockTransferStatus.Sent);

        await ApplyOnBoxAsync(source, snapshot);

        var transfer = (await ReadTransferAsync(transferId))!;
        transfer.Status.ShouldBe(StockTransferStatus.Received);
        transfer.Lines.Single().ReceivedQuantity.ShouldBe(3.5m);
    }

    [Fact]
    public async Task Should_Let_Destination_Box_Receive_When_Draft_From_Bootstrap_Arrives_As_Sent()
    {
        var destination = await ArrangeBoxedBranchAsync();
        var source = await ArrangeBoxlessBranchAsync();
        var definition = await ArrangeDefinitionAsync();
        var transferId = await InsertCloudSentTransferAsync(source, destination.BranchId, definition, quantity: 3m, unitCost: 7m);
        var snapshot = await ExportAsync(destination);
        // Hedef kutu transferi başlangıç paketiyle taslak olarak almıştı; gönderim kutuya ulaşmadı.
        await SetTransferValuesAsync(transferId, StockTransferStatus.Draft,
            root => { root["SentAt"] = null; root["SentByUserId"] = null; },
            line => line["UnitCostAtSend"] = 0m);

        await ApplyOnBoxAsync(destination, snapshot);

        var transfer = (await ReadTransferAsync(transferId))!;
        transfer.Status.ShouldBe(StockTransferStatus.Sent);
        transfer.Lines.Single().UnitCostAtSend.ShouldBe(7m);
        await OnBoxAsync(destination, () => GetRequiredService<IStockTransferAppService>().ReceiveAsync(transferId,
            new ReceiveStockTransferDto { Lines = { new ReceiveStockTransferLineDto { LineId = transfer.Lines.Single().Id, ReceivedQuantity = 3m } } }));
        (await ReadTransferAsync(transferId))!.Status.ShouldBe(StockTransferStatus.Received);
    }

    [Fact]
    public async Task Should_Keep_Local_Receipt_When_Sent_State_Arrives()
    {
        var destination = await ArrangeBoxedBranchAsync();
        var source = await ArrangeBoxlessBranchAsync();
        var definition = await ArrangeDefinitionAsync();
        var transferId = await InsertCloudSentTransferAsync(source, destination.BranchId, definition, quantity: 3m, unitCost: 7m);
        var snapshot = await ExportAsync(destination);
        var lineId = (await ReadTransferAsync(transferId))!.Lines.Single().Id;
        await OnBoxAsync(destination, () => GetRequiredService<IStockTransferAppService>().ReceiveAsync(transferId,
            new ReceiveStockTransferDto { Lines = { new ReceiveStockTransferLineDto { LineId = lineId, ReceivedQuantity = 2m } } }));

        await ApplyOnBoxAsync(destination, snapshot);

        var transfer = (await ReadTransferAsync(transferId))!;
        transfer.Status.ShouldBe(StockTransferStatus.Received);
        transfer.Lines.Single().ReceivedQuantity.ShouldBe(2m);
    }

    [Fact]
    public async Task Should_Leave_Box_Sent_Transfer_Unchanged_When_Cloud_Holds_It_As_Draft()
    {
        var source = await ArrangeBoxedBranchAsync();
        var destination = await ArrangeBoxlessBranchAsync();
        var definition = await ArrangeDefinitionAsync();
        await ArrangeCardAsync(source.BranchId, definition, quantity: 10m, unitCost: 5m);
        var transferId = await SendOnBoxAsync(source, destination, definition, quantity: 4m);
        await RestoreTransferStateAsync(transferId, StockTransferStatus.Draft);
        var snapshot = await ExportAsync(source);
        await RestoreTransferStateAsync(transferId, StockTransferStatus.Sent);

        await ApplyOnBoxAsync(source, snapshot);

        TransferIdsOf(snapshot).ShouldNotContain(transferId);
        (await ReadTransferAsync(transferId))!.Status.ShouldBe(StockTransferStatus.Sent);
    }

    [Fact]
    public async Task Should_Keep_Send_Cost_And_Batches_When_Draft_Cancellation_Arrives_On_Sent_Box_Transfer()
    {
        var source = await ArrangeBoxedBranchAsync();
        var destination = await ArrangeBoxlessBranchAsync();
        var definition = await ArrangeDefinitionAsync();
        await ArrangeCardAsync(source.BranchId, definition, quantity: 10m, unitCost: 5m);
        var transferId = await SendOnBoxAsync(source, destination, definition, quantity: 4m);
        var sent = (await ReadTransferAsync(transferId))!.Lines.Single();
        sent.SourceBatchAllocations.ShouldNotBeEmpty();
        await CancelDraftInCloudAsync(transferId);
        var snapshot = await ExportAsync(source);
        await RestoreBoxSentStateAsync(transferId, sent);

        await ApplyOnBoxAsync(source, snapshot);

        var transfer = (await ReadTransferAsync(transferId))!;
        transfer.Status.ShouldBe(StockTransferStatus.Cancelled);
        transfer.Lines.Single().UnitCostAtSend.ShouldBe(5m);
        transfer.Lines.Single().SourceBatchAllocationsJson.ShouldBe(sent.SourceBatchAllocationsJson);
    }

    [Fact]
    public async Task Should_Not_Change_Transfer_When_Same_State_Arrives_Twice()
    {
        var source = await ArrangeBoxedBranchAsync();
        var destination = await ArrangeBoxlessBranchAsync();
        var definition = await ArrangeDefinitionAsync();
        await ArrangeCardAsync(source.BranchId, definition, quantity: 10m, unitCost: 5m);
        var transferId = await SendOnBoxAsync(source, destination, definition, quantity: 4m);
        var snapshot = await ExportAsync(source);
        var before = (await ReadTransferAsync(transferId))!;

        await ApplyOnBoxAsync(source, snapshot);
        await ApplyOnBoxAsync(source, snapshot);

        var after = (await ReadTransferAsync(transferId))!;
        after.Status.ShouldBe(StockTransferStatus.Sent);
        after.ConcurrencyStamp.ShouldBe(before.ConcurrencyStamp);
    }

    [Fact]
    public async Task Should_Not_Write_Event_When_Transfer_Is_Inserted_From_Channel()
    {
        var destination = await ArrangeBoxedBranchAsync();
        var source = await ArrangeBoxlessBranchAsync();
        var definition = await ArrangeDefinitionAsync();
        var transferId = await InsertCloudSentTransferAsync(source, destination.BranchId, definition, quantity: 3m, unitCost: 7m);
        var snapshot = await ExportAsync(destination);
        await ForgetTransferAsync(transferId);

        await ApplyOnBoxAsync(destination, snapshot);

        (await ReadTransferAsync(transferId)).ShouldNotBeNull();
        (await EventsAsync(destination.BranchId)).ShouldBeEmpty();
    }

    [Fact]
    public async Task Should_Not_Write_Transfer_Event_When_Transfer_Is_Updated_From_Channel()
    {
        var source = await ArrangeBoxedBranchAsync();
        var destination = await ArrangeBoxlessBranchAsync();
        var definition = await ArrangeDefinitionAsync();
        await ArrangeCardAsync(source.BranchId, definition, quantity: 10m, unitCost: 5m);
        var transferId = await SendOnBoxAsync(source, destination, definition, quantity: 4m);
        await EditCloudTransferAsync(transferId, t => t.Receive(Guid.NewGuid(), Now, t.Lines.ToDictionary(x => x.Id, x => x.SentQuantity)));
        var snapshot = await ExportAsync(source);
        await RestoreTransferStateAsync(transferId, StockTransferStatus.Sent);
        var transferEventsBefore = (await EventsAsync(source.BranchId)).Count(x => x.EventType == SyncEventTypes.StockTransfer);

        await ApplyOnBoxAsync(source, snapshot);

        (await ReadTransferAsync(transferId))!.Status.ShouldBe(StockTransferStatus.Received);
        (await EventsAsync(source.BranchId)).Count(x => x.EventType == SyncEventTypes.StockTransfer).ShouldBe(transferEventsBefore);
    }

    [Fact]
    public async Task Should_Keep_Transfer_When_It_Drops_Out_Of_Channel()
    {
        var source = await ArrangeBoxedBranchAsync();
        var destination = await ArrangeBoxlessBranchAsync();
        var definition = await ArrangeDefinitionAsync();
        await ArrangeCardAsync(source.BranchId, definition, quantity: 10m, unitCost: 5m);
        var transferId = await SendOnBoxAsync(source, destination, definition, quantity: 4m);
        await EditCloudTransferAsync(transferId, t => t.Cancel(Now.AddDays(-DefinitionSyncConsts.ClosedTransferWindowDays - 1)));
        var snapshot = await ExportAsync(source);
        await RestoreTransferStateAsync(transferId, StockTransferStatus.Sent);

        await ApplyOnBoxAsync(source, snapshot);

        TransferIdsOf(snapshot).ShouldNotContain(transferId);
        (await ReadTransferAsync(transferId))!.Status.ShouldBe(StockTransferStatus.Sent);
        (await ReadCardAsync(source.BranchId, definition))!.CurrentStock.ShouldBe(6m);
    }

    /* Kutunun kendi sınır denetimi: bulutun filtresi bozulsa da komşu şubenin ya da kiracının transferi yazılmaz. */

    [Fact]
    public async Task Should_Reject_Channel_And_Not_Insert_When_Transfer_Is_Not_Of_Box_Branch()
    {
        var destination = await ArrangeBoxedBranchAsync();
        var source = await ArrangeBoxlessBranchAsync();
        var definition = await ArrangeDefinitionAsync();
        var transferId = await InsertCloudSentTransferAsync(source, destination.BranchId, definition, quantity: 3m, unitCost: 7m);
        var snapshot = TamperTransfer(await ExportAsync(destination), transferId,
            row => row.Values[nameof(StockTransfer.DestinationOrganizationUnitId)] = JsonSerializer.SerializeToElement(Guid.NewGuid()));
        await ForgetTransferAsync(transferId);

        var exception = await Should.ThrowAsync<BusinessException>(() => ApplyOnBoxAsync(destination, snapshot));

        exception.Code.ShouldBe(SyncErrorCodes.BootstrapPackageScopeMismatch);
        (await ReadTransferAsync(transferId)).ShouldBeNull();
    }

    [Fact]
    public async Task Should_Reject_Channel_And_Not_Insert_When_Transfer_Is_Of_Another_Tenant()
    {
        var destination = await ArrangeBoxedBranchAsync();
        var source = await ArrangeBoxlessBranchAsync();
        var definition = await ArrangeDefinitionAsync();
        var transferId = await InsertCloudSentTransferAsync(source, destination.BranchId, definition, quantity: 3m, unitCost: 7m);
        var snapshot = TamperTransfer(await ExportAsync(destination), transferId,
            row => row.Values[nameof(StockTransfer.TenantId)] = JsonSerializer.SerializeToElement(Guid.NewGuid()));
        await ForgetTransferAsync(transferId);

        var exception = await Should.ThrowAsync<BusinessException>(() => ApplyOnBoxAsync(destination, snapshot));

        exception.Code.ShouldBe(SyncErrorCodes.BootstrapPackageScopeMismatch);
        (await ReadTransferAsync(transferId)).ShouldBeNull();
    }

    [Fact]
    public async Task Should_Skip_Transfer_And_Keep_Round_When_Cancellation_Arrives_Without_Time()
    {
        var (source, definition, transferId, _) = await ArrangeCancelledInCloudAsync();
        var snapshot = TamperTransfer(await ExportThenRestoreSentAsync(source, transferId), transferId,
            row => row.Values[nameof(StockTransfer.CancelledAt)] = JsonSerializer.SerializeToElement<DateTime?>(null));

        await ApplyOnBoxAsync(source, snapshot);

        (await ReadTransferAsync(transferId))!.Status.ShouldBe(StockTransferStatus.Sent);
        (await ReadCardAsync(source.BranchId, definition))!.CurrentStock.ShouldBe(6m);
    }

    [Fact]
    public async Task Should_Skip_Transfer_And_Keep_Round_When_Receipt_Arrives_Without_Time()
    {
        var source = await ArrangeBoxedBranchAsync();
        var destination = await ArrangeBoxlessBranchAsync();
        var definition = await ArrangeDefinitionAsync();
        await ArrangeCardAsync(source.BranchId, definition, quantity: 10m, unitCost: 5m);
        var transferId = await SendOnBoxAsync(source, destination, definition, quantity: 4m);
        await EditCloudTransferAsync(transferId, t => t.Receive(Guid.NewGuid(), Now, t.Lines.ToDictionary(x => x.Id, x => x.SentQuantity)));
        var snapshot = TamperTransfer(await ExportAsync(source), transferId,
            row => row.Values[nameof(StockTransfer.ReceivedAt)] = JsonSerializer.SerializeToElement<DateTime?>(null));
        await RestoreTransferStateAsync(transferId, StockTransferStatus.Sent);

        await ApplyOnBoxAsync(source, snapshot);

        var transfer = (await ReadTransferAsync(transferId))!;
        transfer.Status.ShouldBe(StockTransferStatus.Sent);
        transfer.Lines.Single().ReceivedQuantity.ShouldBeNull();
    }

    /* Kaynak kutuda geri yükleme (R3) */

    [Fact]
    public async Task Should_Restore_Source_Stock_On_Box_When_Cloud_Cancellation_Arrives()
    {
        var (source, definition, transferId, _) = await ArrangeCancelledInCloudAsync();

        (await ReadCardAsync(source.BranchId, definition))!.CurrentStock.ShouldBe(6m);
        await ApplyOnBoxAsync(source, await ExportThenRestoreSentAsync(source, transferId));

        (await ReadCardAsync(source.BranchId, definition))!.CurrentStock.ShouldBe(10m);
        (await ReadTransferAsync(transferId))!.Status.ShouldBe(StockTransferStatus.Cancelled);
    }

    [Fact]
    public async Task Should_Restore_At_Send_Cost_With_Equal_Card_Cost_On_Box_And_Cloud()
    {
        var (source, definition, transferId, cloudView) = await ArrangeCancelledInCloudAsync(purchaseAfterSend: (6m, 10m));

        await ApplyOnBoxAsync(source, await ExportThenRestoreSentAsync(source, transferId));

        // 6 kg 5'ten kalan + 6 kg 10'dan alınan + 4 kg 5'ten geri gelen: (30 + 60 + 20) / 16.
        var restore = (await TransactionsAsync(source.BranchId, definition)).Single(x => x.Quantity == 4m);
        restore.UnitCost.ShouldBe(5m);
        var boxCard = (await ReadCardAsync(source.BranchId, definition))!;
        boxCard.UnitCost.ShouldBe(6.875m);

        await ForgetBoxStockAsync(source, definition, cloudView);
        await IngestAsync(source);

        (await ReadCardAsync(source.BranchId, definition))!.UnitCost.ShouldBe(boxCard.UnitCost);
    }

    [Fact]
    public async Task Should_Send_Restore_To_Cloud_With_Equal_Balance()
    {
        var (source, definition, transferId, cloudView) = await ArrangeCancelledInCloudAsync();

        await ApplyOnBoxAsync(source, await ExportThenRestoreSentAsync(source, transferId));

        var restoreEvent = (await EventsAsync(source.BranchId)).Last();
        restoreEvent.EventType.ShouldBe(SyncEventTypes.StockTransaction);
        var boxCard = (await ReadCardAsync(source.BranchId, definition))!;

        await ForgetBoxStockAsync(source, definition, cloudView);
        await IngestAsync(source);

        (await ReadCardAsync(source.BranchId, definition))!.CurrentStock.ShouldBe(boxCard.CurrentStock);
    }

    [Fact]
    public async Task Should_Restore_On_Source_Box_When_Destination_Box_Cancels()
    {
        var source = await ArrangeBoxedBranchAsync();
        var destination = await ArrangeBoxedBranchAsync();
        var definition = await ArrangeDefinitionAsync();
        await ArrangeCardAsync(source.BranchId, definition, quantity: 10m, unitCost: 5m);
        var cloudView = await CaptureCardAsync(source.BranchId, definition);
        var transferId = await SendOnBoxAsync(source, destination.BranchId, definition, quantity: 4m);

        // Hedef kutu transferi kanaldan alır, iptal eder ve buluta bildirir. Kaynağın olayları buluta en sonda
        // bir kez verilir: aynı olay ikinci kez verilirse bulut onu mükerrer sayar ve uygulamaz.
        TransferIdsOf(await ExportAsync(destination)).ShouldContain(transferId);
        await OnBoxAsync(destination, () => GetRequiredService<IStockTransferAppService>().CancelAsync(transferId));
        await IngestAsync(destination);
        (await ReadCardAsync(source.BranchId, definition))!.CurrentStock.ShouldBe(6m);

        await ApplyOnBoxAsync(source, await ExportThenRestoreSentAsync(source, transferId));

        var boxCard = (await ReadCardAsync(source.BranchId, definition))!;
        boxCard.CurrentStock.ShouldBe(10m);

        await ForgetBoxStockAsync(source, definition, cloudView);
        await IngestAsync(source);
        (await ReadCardAsync(source.BranchId, definition))!.CurrentStock.ShouldBe(boxCard.CurrentStock);
    }

    [Fact]
    public async Task Should_Restore_When_Source_Business_Day_Is_Closed()
    {
        var (source, definition, transferId, _) = await ArrangeCancelledInCloudAsync();
        var snapshot = await ExportThenRestoreSentAsync(source, transferId);
        await CloseBusinessDayAsync(source);

        await ApplyOnBoxAsync(source, snapshot);

        (await ReadCardAsync(source.BranchId, definition))!.CurrentStock.ShouldBe(10m);
    }

    [Fact]
    public async Task Should_Restore_When_Source_Count_Is_In_Progress()
    {
        var (source, definition, transferId, _) = await ArrangeCancelledInCloudAsync();
        var snapshot = await ExportThenRestoreSentAsync(source, transferId);
        using (AsCloudWrite())
        {
            await WithUnfilteredUow(() => GetRequiredService<BranchOperationStateManager>()
                .FreezeAsync(source.BranchId, BranchFreezeReason.StockCount, referenceId: null, source.UserId));
        }

        await ApplyOnBoxAsync(source, snapshot);

        (await ReadCardAsync(source.BranchId, definition))!.CurrentStock.ShouldBe(10m);
    }

    [Fact]
    public async Task Should_Not_Restore_Twice_When_Cancellation_Arrives_Again()
    {
        var (source, definition, transferId, _) = await ArrangeCancelledInCloudAsync();
        var snapshot = await ExportThenRestoreSentAsync(source, transferId);

        await ApplyOnBoxAsync(source, snapshot);
        await ApplyOnBoxAsync(source, snapshot);

        (await ReadCardAsync(source.BranchId, definition))!.CurrentStock.ShouldBe(10m);
        (await TransactionsAsync(source.BranchId, definition)).Count(x => x.Quantity == 4m).ShouldBe(1);
    }

    [Fact]
    public async Task Should_Not_Write_Stock_When_Draft_Transfer_Is_Cancelled()
    {
        var source = await ArrangeBoxedBranchAsync();
        var destination = await ArrangeBoxlessBranchAsync();
        var definition = await ArrangeDefinitionAsync();
        await ArrangeCardAsync(source.BranchId, definition, quantity: 10m, unitCost: 5m);
        var transferId = await SendOnBoxAsync(source, destination, definition, quantity: 4m, send: false);
        var transactionsBefore = (await TransactionsAsync(source.BranchId, definition)).Count;
        await EditCloudTransferAsync(transferId, t => t.Cancel(Now));
        var snapshot = await ExportAsync(source);
        await RestoreTransferStateAsync(transferId, StockTransferStatus.Draft);

        await ApplyOnBoxAsync(source, snapshot);

        (await ReadTransferAsync(transferId))!.Status.ShouldBe(StockTransferStatus.Cancelled);
        (await TransactionsAsync(source.BranchId, definition)).Count.ShouldBe(transactionsBefore);
        (await ReadCardAsync(source.BranchId, definition))!.CurrentStock.ShouldBe(10m);
    }

    [Fact]
    public async Task Should_Return_To_Pre_Send_Balance_When_Offline_Send_Meets_Cloud_Draft_Cancellation()
    {
        var source = await ArrangeBoxedBranchAsync();
        var destination = await ArrangeBoxlessBranchAsync();
        var definition = await ArrangeDefinitionAsync();
        await ArrangeCardAsync(source.BranchId, definition, quantity: 10m, unitCost: 5m);
        var cloudView = await CaptureCardAsync(source.BranchId, definition);
        var transferId = await SendOnBoxAsync(source, destination, definition, quantity: 4m);
        var sent = (await ReadTransferAsync(transferId))!.Lines.Single();
        await CancelDraftInCloudAsync(transferId);
        var snapshot = await ExportAsync(source);
        await RestoreBoxSentStateAsync(transferId, sent);

        await ApplyOnBoxAsync(source, snapshot);

        (await ReadCardAsync(source.BranchId, definition))!.CurrentStock.ShouldBe(10m);

        // Bulut kaynağın gönderimini iptalden sonra görür: gönderim uygulanmaz, stok hareketleri uygulanır.
        await ForgetBoxStockAsync(source, definition, cloudView);
        await CancelDraftInCloudAsync(transferId);
        await IngestAsync(source);
        (await ReadCardAsync(source.BranchId, definition))!.CurrentStock.ShouldBe(10m);
        (await ReadTransferAsync(transferId))!.Status.ShouldBe(StockTransferStatus.Cancelled);
    }

    [Fact]
    public async Task Should_Converge_Between_Two_Boxed_Branches()
    {
        var source = await ArrangeBoxedBranchAsync();
        var destination = await ArrangeBoxedBranchAsync();
        var definition = await ArrangeDefinitionAsync();
        await ArrangeCardAsync(source.BranchId, definition, quantity: 10m, unitCost: 5m);
        var sourceCloudView = await CaptureCardAsync(source.BranchId, definition);
        var transferId = await SendOnBoxAsync(source, destination.BranchId, definition, quantity: 4m);

        var destinationSnapshot = await ExportAsync(destination);
        TransferIdsOf(destinationSnapshot).ShouldContain(transferId);
        var lineId = (await ReadTransferAsync(transferId))!.Lines.Single().Id;
        await OnBoxAsync(destination, () => GetRequiredService<IStockTransferAppService>().ReceiveAsync(transferId,
            new ReceiveStockTransferDto { Lines = { new ReceiveStockTransferLineDto { LineId = lineId, ReceivedQuantity = 4m } } }));

        var sourceSnapshot = await ExportAsync(source);
        await RestoreTransferStateAsync(transferId, StockTransferStatus.Sent);
        await ApplyOnBoxAsync(source, sourceSnapshot);

        (await ReadTransferAsync(transferId))!.Status.ShouldBe(StockTransferStatus.Received);
        var sourceBoxCard = (await ReadCardAsync(source.BranchId, definition))!;
        var destinationBoxCard = (await ReadCardAsync(destination.BranchId, definition))!;
        sourceBoxCard.CurrentStock.ShouldBe(6m);
        destinationBoxCard.CurrentStock.ShouldBe(4m);

        // Bulut iki kutunun stok hareketini görmemiş hâle döner; iki kutunun olayları buluta bir kez verilir.
        await ForgetBoxStockAsync(source, definition, sourceCloudView);
        await ForgetBoxStockAsync(destination, definition, cloudView: null);
        await IngestAsync(source);
        await IngestAsync(destination);

        var sourceCloudCard = (await ReadCardAsync(source.BranchId, definition))!;
        var destinationCloudCard = (await ReadCardAsync(destination.BranchId, definition))!;
        sourceCloudCard.CurrentStock.ShouldBe(sourceBoxCard.CurrentStock);
        sourceCloudCard.UnitCost.ShouldBe(sourceBoxCard.UnitCost);
        destinationCloudCard.CurrentStock.ShouldBe(destinationBoxCard.CurrentStock);
        destinationCloudCard.UnitCost.ShouldBe(destinationBoxCard.UnitCost);
    }

    /* ========================================
     * DÜZENEK
     * ======================================== */

    private sealed record BoxedBranch(Guid BranchId, Guid UserId, Guid BoxId, string Credential, Guid TerminalId);

    private sealed record CardState(decimal Stock, decimal UnitCost, Dictionary<Guid, decimal> Batches);

    private DateTime Now => GetRequiredService<Volo.Abp.Timing.IClock>().Now;

    /// <summary>Kutusu aktif şube: kullanıcı, açık iş günü, terminal, kayıtlı kutu, yazma otoritesi kutuda.</summary>
    private async Task<BoxedBranch> ArrangeBoxedBranchAsync()
    {
        var now = DateTime.Now;
        var branchId = Guid.NewGuid();
        var userId = Guid.NewGuid();
        var suffix = Guid.NewGuid().ToString("N")[..8];
        Guid boxId = default, terminalId = default;
        var credential = string.Empty;

        await WithUow(async () =>
        {
            await GetRequiredService<OrganizationUnitManager>().CreateAsync(
                new OrganizationUnit(branchId, $"Transfer şubesi {branchId:N}", tenantId: _tenantId));
            var user = new IdentityUser(userId, $"tr-{userId:N}", $"{userId:N}@test.local", _tenantId);
            user.AddOrganizationUnit(branchId);
            await GetRequiredService<IRepository<IdentityUser, Guid>>().InsertAsync(user, autoSave: true);

            var day = new BusinessDay(Guid.NewGuid(), branchId, DateOnly.FromDateTime(now), now.AddHours(-1), userId)
                { CreationTime = now.AddHours(-1) };
            using (AsCloudWrite())
            {
                await GetRequiredService<IRepository<BusinessDay, Guid>>().InsertAsync(day, autoSave: true);
            }

            var box = await GetRequiredService<BranchBoxManager>().CreateAsync(branchId, $"Transfer kutusu {suffix}");
            boxId = box.Id;
            var terminal = new HardwareTerminal(Guid.NewGuid(), branchId, box.Id, $"Transfer terminali {suffix}");
            await GetRequiredService<IRepository<HardwareTerminal, Guid>>().InsertAsync(terminal, autoSave: true);
            terminalId = terminal.Id;
        });

        var manager = GetRequiredService<BranchBoxManager>();
        await WithUnfilteredUow(async () =>
        {
            var token = await manager.IssueEnrollmentTokenAsync(boxId);
            credential = (await manager.EnrollAsync(boxId, token)).Credential;
            await ActivateBoxForTestAsync(boxId);
        });
        await WithUnfilteredUow(() => GetRequiredService<BranchOperationStateManager>().AssignBranchAuthorityAsync(branchId, boxId));
        await WithUow(() => GetRequiredService<ISettingManager>().SetAsync(
            SyncSettings.DefinitionSyncEnabled, "true",
            ConfigurationSyncConsts.TenantProviderName, providerKey: null, forceToSet: true));

        return new BoxedBranch(branchId, userId, boxId, credential, terminalId);
    }

    private async Task<Guid> ArrangeBoxlessBranchAsync()
    {
        var branchId = Guid.NewGuid();
        await WithUow(() => GetRequiredService<OrganizationUnitManager>().CreateAsync(
            new OrganizationUnit(branchId, $"Kutusuz şube {branchId:N}", tenantId: _tenantId)));
        return branchId;
    }

    private async Task<Guid> ArrangeDefinitionAsync()
    {
        var suffix = Guid.NewGuid().ToString("N")[..8];
        var id = Guid.NewGuid();

        // Kiracı kurucuda alınır: tanım kiracı bağlamının içinde oluşturulur.
        await WithUow(() => GetRequiredService<IRepository<IngredientDefinition, Guid>>().InsertAsync(
            new IngredientDefinition(id, $"Transfer malı {suffix}", $"TRM-{suffix}",
                new UnitOfMeasure("kg", "Kilogram", UnitType.Weight)), autoSave: true));
        return id;
    }

    /// <summary>Şubenin partili stoğu; kutuya başlangıç paketiyle inmiş, iki tarafta aynı.</summary>
    private async Task ArrangeCardAsync(Guid branchId, Guid definitionId, decimal quantity, decimal unitCost)
    {
        using (AsCloudWrite())
        {
            await WithUnfilteredUow(async () =>
            {
                var inventory = GetRequiredService<InventoryManager>();
                var card = await inventory.GetOrCreateIngredientAsync(definitionId, branchId);
                await inventory.AddStockAsync(card.Id, quantity, "kg", StockTransactionType.Purchase, unitCost: unitCost,
                    batchNumber: "LOT-1", overrideBranchFreeze: true);
            });
        }
    }

    /// <summary>Kutusuz kaynak şubenin bulutta gönderdiği tek satırlı transfer.</summary>
    private async Task<Guid> InsertCloudSentTransferAsync(Guid source, Guid destination, Guid definitionId, decimal quantity, decimal unitCost)
    {
        StockTransfer transfer;
        using (GetRequiredService<ICurrentTenant>().Change(_tenantId))
        {
            transfer = new StockTransfer(Guid.NewGuid(), source, destination, $"TR-{Guid.NewGuid():N}"[..12]);
        }

        transfer.AddLines(new[] { (definitionId, quantity, "kg") });
        transfer.Send(Guid.NewGuid(), Now, new Dictionary<Guid, decimal> { [definitionId] = unitCost });
        using (AsCloudWrite())
        {
            await WithUnfilteredUow(() => GetRequiredService<IRepository<StockTransfer, Guid>>().InsertAsync(transfer, autoSave: true));
        }

        return transfer.Id;
    }

    /// <summary>Kaynak kutuda oluşturulup (isteğe bağlı) gönderilen transfer.</summary>
    private async Task<Guid> SendOnBoxAsync(BoxedBranch source, Guid destination, Guid definitionId, decimal quantity, bool send = true)
    {
        var transferId = Guid.Empty;
        await OnBoxAsync(source, async () =>
        {
            var service = GetRequiredService<IStockTransferAppService>();
            transferId = (await service.CreateAsync(new CreateStockTransferDto
            {
                DestinationOrganizationUnitId = destination,
                Lines = { new CreateStockTransferLineDto { IngredientDefinitionId = definitionId, SentQuantity = quantity, UnitCode = "kg" } }
            })).Id;
            if (send)
            {
                await service.SendAsync(transferId);
            }
        });
        return transferId;
    }

    /// <summary>
    /// Kutulu kaynağın gönderdiği transferi kutusuz hedef bulutta iptal etmiş. İsteğe bağlı olarak kaynak kutu
    /// gönderimden sonra başka bir maliyetle mal almıştır. Kartın gönderimden önceki hâli de döner.
    /// </summary>
    private async Task<(BoxedBranch Source, Guid Definition, Guid TransferId, CardState CloudView)> ArrangeCancelledInCloudAsync(
        (decimal Quantity, decimal UnitCost)? purchaseAfterSend = null)
    {
        var source = await ArrangeBoxedBranchAsync();
        var destination = await ArrangeBoxlessBranchAsync();
        var definition = await ArrangeDefinitionAsync();
        await ArrangeCardAsync(source.BranchId, definition, quantity: 10m, unitCost: 5m);
        var cloudView = await CaptureCardAsync(source.BranchId, definition);
        var transferId = await SendOnBoxAsync(source, destination, definition, quantity: 4m);

        if (purchaseAfterSend is { } purchase)
        {
            await OnBoxAsync(source, async () =>
            {
                var inventory = GetRequiredService<InventoryManager>();
                var card = await inventory.GetOrCreateIngredientAsync(definition, source.BranchId);
                await inventory.AddStockAsync(card.Id, purchase.Quantity, "kg", StockTransactionType.Purchase,
                    unitCost: purchase.UnitCost, batchNumber: "LOT-2");
            });
        }

        await EditCloudTransferAsync(transferId, t => t.Cancel(Now));
        return (source, definition, transferId, cloudView);
    }

    private async Task<DefinitionSnapshotContentDto> ExportThenRestoreSentAsync(BoxedBranch source, Guid transferId)
    {
        var snapshot = await ExportAsync(source);
        await RestoreTransferStateAsync(transferId, StockTransferStatus.Sent);
        return snapshot;
    }

    /* ========================================
     * BULUT ve KUTU HÂLLERİ
     * ======================================== */

    private async Task EditCloudTransferAsync(Guid transferId, Action<StockTransfer> change)
    {
        using (AsCloudWrite())
        {
            await WithUnfilteredUow(async () =>
            {
                var repository = GetRequiredService<IRepository<StockTransfer, Guid>>();
                var transfer = await repository.GetAsync(transferId, includeDetails: true);
                change(transfer);
                await repository.UpdateAsync(transfer, autoSave: true);
            });
        }
    }

    /// <summary>Bulut transferi taslakken iptal edilmiş görür: gönderim bilgisi bulutta hiç yoktur.</summary>
    private Task CancelDraftInCloudAsync(Guid transferId) => SetTransferValuesAsync(transferId, StockTransferStatus.Cancelled,
        root => { root["SentAt"] = null; root["SentByUserId"] = null; root["CancelledAt"] = Now; },
        line => { line["UnitCostAtSend"] = 0m; line["SourceBatchAllocationsJson"] = null; });

    /// <summary>Kutunun kendi gönderdiği hâl: gönderilmiş, gönderim maliyeti ve partileriyle.</summary>
    private Task RestoreBoxSentStateAsync(Guid transferId, StockTransferLine sent) => SetTransferValuesAsync(transferId,
        StockTransferStatus.Sent,
        root => { root["SentAt"] = Now; root["CancelledAt"] = null; },
        line => { line["UnitCostAtSend"] = sent.UnitCostAtSend; line["SourceBatchAllocationsJson"] = sent.SourceBatchAllocationsJson; });

    /// <summary>Transferin durumu verilen hâle döner; sonraki durumun alanları silinir.</summary>
    private Task RestoreTransferStateAsync(Guid transferId, StockTransferStatus status) => SetTransferValuesAsync(transferId, status,
        root =>
        {
            root["CancelledAt"] = null;
            root["ReceivedAt"] = null;
            root["ReceivedByUserId"] = null;
            if (status == StockTransferStatus.Draft)
            {
                root["SentAt"] = null;
            }
        },
        line => line["ReceivedQuantity"] = null);

    private async Task SetTransferValuesAsync(Guid transferId, StockTransferStatus status,
        Action<Dictionary<string, object?>> root, Action<Dictionary<string, object?>> line)
    {
        using (AsCloudWrite())
        {
            await WithUnfilteredUow(async () =>
            {
                var repository = GetRequiredService<IRepository<StockTransfer, Guid>>();
                var transfer = await repository.GetAsync(transferId, includeDetails: true);
                var db = await repository.GetDbContextAsync();

                var rootValues = new Dictionary<string, object?> { [nameof(StockTransfer.Status)] = status };
                root(rootValues);
                foreach (var (name, value) in rootValues)
                {
                    db.Entry(transfer).Property(name).CurrentValue = value;
                }

                foreach (var transferLine in transfer.Lines)
                {
                    var lineValues = new Dictionary<string, object?>();
                    line(lineValues);
                    foreach (var (name, value) in lineValues)
                    {
                        db.Entry(transferLine).Property(name).CurrentValue = value;
                    }
                }

                await db.SaveChangesAsync();
            });
        }
    }

    /// <summary>Transfer kutuda yok: kanal onu kutuya indirmemiş.</summary>
    private async Task ForgetTransferAsync(Guid transferId)
    {
        using (AsCloudWrite())
        {
            await WithUnfilteredUow(async () =>
            {
                using var deleted = GetRequiredService<IDataFilter>().Disable<ISoftDelete>();
                await GetRequiredService<IRepository<StockTransfer, Guid>>().HardDeleteAsync(x => x.Id == transferId);
            });
        }
    }

    /// <summary>Kartın ve partilerinin bulutun gördüğü hâli: kutunun işlemlerinden önce alınır.</summary>
    private async Task<CardState> CaptureCardAsync(Guid branchId, Guid definitionId)
    {
        var card = (await ReadCardAsync(branchId, definitionId))!;
        Dictionary<Guid, decimal> batches = null!;
        await WithUnfilteredUow(async () => batches = (await GetRequiredService<IRepository<StockBatch, Guid>>()
            .GetListAsync(x => x.IngredientId == card.Id)).ToDictionary(x => x.Id, x => x.Quantity));
        return new CardState(card.CurrentStock, card.UnitCost, batches);
    }

    /// <summary>
    /// Bulut kutunun stok hareketlerini görmemiş hâle döner: kutunun olay yazdığı hareketler silinir, kart ve partileri
    /// verilen hâle (yoksa boşa) döner.
    /// </summary>
    private async Task ForgetBoxStockAsync(BoxedBranch branch, Guid definitionId, CardState? cloudView)
    {
        var boxTransactionIds = (await EventsAsync(branch.BranchId))
            .Where(x => x.EventType == SyncEventTypes.StockTransaction)
            .Select(x => Guid.Parse(x.StreamId[(x.StreamId.IndexOf('/') + 1)..]))
            .ToList();
        var cardId = IngredientStockCardId.Create(_tenantId, definitionId, branch.BranchId);

        using (AsCloudWrite())
        {
            await WithUnfilteredUow(async () =>
            {
                await DeleteAsync<StockTransaction>(x => boxTransactionIds.Contains(x.Id));
                await DeleteAsync<IngredientCostHistory>(x => x.IngredientId == cardId);

                if (cloudView == null)
                {
                    await DeleteAsync<StockBatch>(x => x.IngredientId == cardId);
                    await DeleteAsync<Ingredient>(x => x.Id == cardId);
                    return;
                }

                var keep = cloudView.Batches.Keys.ToList();
                await DeleteAsync<StockBatch>(x => x.IngredientId == cardId && !keep.Contains(x.Id));

                var batchRepository = GetRequiredService<IRepository<StockBatch, Guid>>();
                var db = await batchRepository.GetDbContextAsync();
                foreach (var batch in await batchRepository.GetListAsync(x => x.IngredientId == cardId))
                {
                    db.Entry(batch).Property(nameof(StockBatch.Quantity)).CurrentValue = cloudView.Batches[batch.Id];
                }

                var card = await GetRequiredService<IRepository<Ingredient, Guid>>().GetAsync(cardId);
                db.Entry(card).Property(nameof(Ingredient.CurrentStock)).CurrentValue = cloudView.Stock;
                db.Entry(card).Property(nameof(Ingredient.UnitCost)).CurrentValue = cloudView.UnitCost;
                await db.SaveChangesAsync();
            });
        }
    }

    private async Task CloseBusinessDayAsync(BoxedBranch branch)
    {
        using (AsCloudWrite())
        {
            await WithUnfilteredUow(() => DeleteAsync<BusinessDay>(x => x.OrganizationUnitId == branch.BranchId));
        }
    }

    /* ========================================
     * KANAL, KUTU İSTEĞİ ve ALIM
     * ======================================== */

    /// <summary>Bulutun kanal ucu; istek kiracının adresinden gelir, kiracı çözülmüştür.</summary>
    private async Task<DefinitionSnapshotContentDto> ExportAsync(BoxedBranch box)
    {
        using var tenant = GetRequiredService<ICurrentTenant>().Change(_tenantId);
        var batch = await GetRequiredService<IDefinitionSyncAppService>().GetDefinitionsAsync(new DefinitionSyncRequestDto
        {
            BoxId = box.BoxId,
            Credential = box.Credential,
            ProtocolVersion = DefinitionSyncConsts.ProtocolVersion
        });
        batch.Accepted.ShouldBeTrue();
        batch.IsEnabled.ShouldBeTrue();
        batch.BatchCount.ShouldBe(1);
        return DefinitionSnapshotSerializer.Deserialize(batch.Content);
    }

    private static Guid[] TransferIdsOf(DefinitionSnapshotContentDto snapshot)
    {
        var section = snapshot.Sections.Single(x => x.Name == DefinitionSyncConsts.StockTransfersSection);
        var content = JsonSerializer.Deserialize<Restaurant.Sync.Bootstrap.Payloads.BootstrapSectionContent>(
            section.Content, Restaurant.Sync.Bootstrap.BootstrapJson.Options)!;
        return content.Entities.TryGetValue(typeof(StockTransfer).FullName!, out var rows)
            ? rows.Select(x => x.Values["Id"].GetGuid()).ToArray()
            : Array.Empty<Guid>();
    }

    /// <summary>Kanalın transfer bölümündeki bir satırı değiştirir; bulutun bozuk ya da eksik içerik gönderdiği hâl.</summary>
    private static DefinitionSnapshotContentDto TamperTransfer(
        DefinitionSnapshotContentDto snapshot, Guid transferId, Action<Restaurant.Sync.Bootstrap.BootstrapRow> change)
    {
        var section = snapshot.Sections.Single(x => x.Name == DefinitionSyncConsts.StockTransfersSection);
        var content = JsonSerializer.Deserialize<Restaurant.Sync.Bootstrap.Payloads.BootstrapSectionContent>(
            section.Content, Restaurant.Sync.Bootstrap.BootstrapJson.Options)!;
        change(content.Entities[typeof(StockTransfer).FullName!].Single(x => x.Values["Id"].GetGuid() == transferId));
        section.Content = JsonSerializer.SerializeToUtf8Bytes(content, Restaurant.Sync.Bootstrap.BootstrapJson.Options);
        return snapshot;
    }

    /// <summary>Kutunun tanım turu: kiracı ve şube kutununkiler, transaction'lı iş birimi, kullanıcı yok.</summary>
    private async Task ApplyOnBoxAsync(BoxedBranch box, DefinitionSnapshotContentDto snapshot)
    {
        using var scope = ServiceProvider.CreateScope();
        var provider = scope.ServiceProvider;
        using var tenant = provider.GetRequiredService<ICurrentTenant>().Change(_tenantId);
        provider.GetRequiredService<ICurrentOrganizationUnit>().Change(box.BranchId);
        using var uow = provider.GetRequiredService<IUnitOfWorkManager>().Begin(requiresNew: true, isTransactional: true);

        var applier = ActivatorUtilities.CreateInstance<DefinitionSnapshotApplier>(provider,
            Options.Create(new DefinitionSyncOptions { TenantId = _tenantId, OrganizationUnitId = box.BranchId }));
        await applier.ApplyAsync(snapshot, box.BoxId);
        await uow.CompleteAsync();
    }

    /// <summary>Kutunun tek bir isteği: şube, yazma otoritesi, kullanıcı ve terminal kutudaki gibi.</summary>
    private async Task OnBoxAsync(BoxedBranch branch, Func<Task> action)
    {
        var current = GetRequiredService<ICurrentOrganizationUnit>();
        var previous = current.Id;
        current.Change(branch.BranchId);
        try
        {
            await WithUow(async () =>
            {
                using var authority = GetRequiredService<IWriteAuthorityContext>().Change(WriteAuthority.Branch(branch.BranchId));
                using var actor = GetRequiredService<ICurrentPrincipalAccessor>().Change(new ClaimsPrincipal(
                    new ClaimsIdentity(new[] { new Claim(AbpClaimTypes.UserId, branch.UserId.ToString()) }, "box-pin")));
                using var terminal = GetRequiredService<ICurrentTerminal>().Change(branch.TerminalId, null);
                await action();
            });
        }
        finally { current.Change(previous); }
    }

    private async Task<List<SyncEventOutbox>> EventsAsync(Guid branchId)
    {
        List<SyncEventOutbox> events = null!;
        await WithUnfilteredUow(async () =>
            events = (await GetRequiredService<IRepository<SyncEventOutbox, Guid>>().GetQueryableAsync())
                .Where(x => x.OrganizationUnitId == branchId).OrderBy(x => x.BranchSeq).ToList());
        return events;
    }

    /// <summary>Kutunun göndericisinin yaptığı gibi şubenin olaylarını sırayla bulutun olay ucuna gönderir.</summary>
    private async Task IngestAsync(BoxedBranch branch)
    {
        foreach (var @event in await EventsAsync(branch.BranchId))
        {
            var result = await GetRequiredService<ISyncEventAppService>().SubmitAsync(
                HttpSyncEventClient.ToRequest(@event.ToEvent(branch.BoxId), branch.Credential));
            result.Error.ShouldBeNull($"{@event.StreamId}#{@event.StreamSeq}");
            result.Accepted.ShouldBeTrue();
        }
    }

    /* ========================================
     * OKUMA
     * ======================================== */

    private async Task<StockTransfer?> ReadTransferAsync(Guid transferId)
    {
        StockTransfer? transfer = null;
        await WithUnfilteredUow(async () =>
            transfer = await GetRequiredService<IRepository<StockTransfer, Guid>>().FindAsync(transferId, includeDetails: true));
        return transfer;
    }

    private async Task<Ingredient?> ReadCardAsync(Guid branchId, Guid definitionId)
    {
        Ingredient? card = null;
        await WithUnfilteredUow(async () => card = await GetRequiredService<IRepository<Ingredient, Guid>>()
            .FindAsync(IngredientStockCardId.Create(_tenantId, definitionId, branchId)));
        return card;
    }

    private async Task<List<StockTransaction>> TransactionsAsync(Guid branchId, Guid definitionId)
    {
        var cardId = IngredientStockCardId.Create(_tenantId, definitionId, branchId);
        List<StockTransaction> transactions = null!;
        await WithUnfilteredUow(async () => transactions = await GetRequiredService<IRepository<StockTransaction, Guid>>()
            .GetListAsync(x => x.IngredientId == cardId));
        return transactions;
    }

    private async Task DeleteAsync<T>(System.Linq.Expressions.Expression<Func<T, bool>> predicate)
        where T : class, Volo.Abp.Domain.Entities.IEntity<Guid>
    {
        var query = await GetRequiredService<IRepository<T, Guid>>().GetQueryableAsync();
        await query.IgnoreQueryFilters().Where(predicate).ExecuteDeleteAsync();
    }

    private async Task WithUow(Func<Task> action)
    {
        using var tenant = GetRequiredService<ICurrentTenant>().Change(_tenantId);
        using var uow = GetRequiredService<IUnitOfWorkManager>().Begin(requiresNew: true, isTransactional: true);
        await action();
        await uow.CompleteAsync();
    }

    private async Task WithUnfilteredUow(Func<Task> action)
    {
        using var disabled = GetRequiredService<IDataFilter>().Disable<IMultiOrganizationUnit>();
        await WithUow(action);
    }
}
