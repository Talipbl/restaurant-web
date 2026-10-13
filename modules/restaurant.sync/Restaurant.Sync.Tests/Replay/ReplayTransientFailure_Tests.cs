using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Threading.Tasks;
using Restaurant.Devices.Services;
using Restaurant.Shared.Data;
using Restaurant.Inventory.Entities;
using Restaurant.Shared.Entities;
using Restaurant.Inventory.Permissions;
using Restaurant.Shared.Organizations;
using Restaurant.Sync.Dtos;
using Restaurant.Sync.Entities;
using Restaurant.Sync.Outbox;
using Restaurant.Sync.Replay;
using Restaurant.Sync.Services;
using Restaurant.Sync.Tests.Outbox;
using Shouldly;
using Volo.Abp.Data;
using Volo.Abp.Domain.Repositories;
using Volo.Abp.Identity;
using Volo.Abp.PermissionManagement;
using Volo.Abp.Uow;
using Xunit;

namespace Restaurant.Sync.Tests.Replay;

/// <summary>
/// Bulutun kendi hatası ve tanımadığı komut, şubenin sıralı kuyruğunu kalıcı olarak durdurmamalı:
/// yanıt geçici rettir, kutu geri çekilerek yeniden dener, hata kalkınca komut uygulanır.
/// </summary>
public class ReplayTransientFailure_Tests : SyncIntegrationTestBase
{
    [Fact]
    public async Task Bilinmeyen_komut_adi_gecici_ret_donmeli()
    {
        var request = await PrepareAsync();
        // Envanter tipli komut kalıcı ret alır; bilinmeyen komut bulutun tanımadığı bir tiple sınanır.
        request.AggregateType = "BulutunBilmedigiTip";
        request.CommandName = "BulutunBilmedigiKomut";

        var result = await GetRequiredService<ISyncCommandAppService>().SubmitAsync(request);

        result.Error.ShouldBe(SyncErrorCodes.ReplayUnsupportedCommand);
        result.IsPermanentFailure.ShouldBeFalse();
    }

    [Fact]
    public async Task Bilinmeyen_komut_surumu_gecici_ret_donmeli()
    {
        var request = await PrepareAsync();
        request.AggregateType = "BulutunBilmedigiTip";
        request.PayloadVersion = 3;

        var result = await GetRequiredService<ISyncCommandAppService>().SubmitAsync(request);

        result.Error.ShouldBe(SyncErrorCodes.ReplayUnsupportedCommand);
        result.IsPermanentFailure.ShouldBeFalse();
    }

    /* Spec 0011 AC-26, AC-27: sipariş ve ödeme kutudan yalnız olayla gelir. */

    [Theory]
    [InlineData("CreateOrder")]
    [InlineData("AddPayment")]
    public async Task Should_Reject_Permanently_Without_Running_When_Legacy_Order_Command_Arrives(string commandName)
    {
        var request = await PrepareAsync();
        request.AggregateType = "Order";
        request.CommandName = commandName;

        var result = await GetRequiredService<ISyncCommandAppService>().SubmitAsync(request);

        result.Accepted.ShouldBeFalse();
        result.IsPermanentFailure.ShouldBeTrue();
        result.Error.ShouldBe(SyncErrorCodes.ReplayOrderCommandRetired);
        await WithUnfilteredUow(async () =>
        {
            (await GetRequiredService<IRepository<Restaurant.Order.Entities.Order, Guid>>()
                .FindAsync(request.AggregateId)).ShouldBeNull();
            (await GetRequiredService<IRepository<SyncCommandInbox, Guid>>().GetListAsync(x => x.CommandId == request.CommandId))
                .ShouldAllBe(x => !x.Applied);
        });
    }

    /* Envanter belgeleri, satınalma siparişi ve stok hareketleri kutudan yalnız olayla gelir. */

    [Theory]
    [InlineData("StockCount", "CreateStockCount")]
    [InlineData("StockTransfer", "SendStockTransfer")]
    [InlineData("ProductionOrder", "CreateProductionOrder")]
    [InlineData("GoodsReceipt", "CreateGoodsReceipt")]
    [InlineData("SupplierReturn", "CreateSupplierReturn")]
    [InlineData("StockTransactionBatch", "CreateStockTransaction")]
    [InlineData("PurchaseOrder", "ClosePurchaseOrder")]
    public async Task Should_Reject_Permanently_Without_Running_When_Legacy_Inventory_Command_Arrives(string aggregateType, string commandName)
    {
        var request = await PrepareAsync();
        request.AggregateType = aggregateType;
        request.CommandName = commandName;

        var result = await GetRequiredService<ISyncCommandAppService>().SubmitAsync(request);

        result.Accepted.ShouldBeFalse();
        result.IsPermanentFailure.ShouldBeTrue();
        result.Error.ShouldBe(SyncErrorCodes.ReplayInventoryCommandRetired);
        await WithUnfilteredUow(async () =>
        {
            (await GetRequiredService<IRepository<StockCount, Guid>>().FindAsync(request.AggregateId)).ShouldBeNull();
            (await GetRequiredService<IRepository<SyncCommandInbox, Guid>>().GetListAsync(x => x.CommandId == request.CommandId))
                .ShouldAllBe(x => !x.Applied);
        });
    }

    /* Kasa oturumu, kasa hareketi ve iş günü kutudan yalnız olayla gelir. */

    [Theory]
    [InlineData("CashSession", "OpenCashSession")]
    [InlineData("CashSession", "CloseCashSession")]
    [InlineData("CashSession", "AddCashMovement")]
    public async Task Should_Reject_Permanently_Without_Running_When_Legacy_Cash_Session_Command_Arrives(string aggregateType, string commandName)
    {
        var request = await PrepareAsync();
        request.AggregateType = aggregateType;
        request.CommandName = commandName;

        var result = await GetRequiredService<ISyncCommandAppService>().SubmitAsync(request);

        result.Accepted.ShouldBeFalse();
        result.IsPermanentFailure.ShouldBeTrue();
        result.Error.ShouldBe(SyncErrorCodes.ReplayCashCommandRetired);
        await WithUnfilteredUow(async () =>
        {
            (await GetRequiredService<IRepository<CashSession, Guid>>().FindAsync(request.AggregateId)).ShouldBeNull();
            (await GetRequiredService<IRepository<SyncCommandInbox, Guid>>().GetListAsync(x => x.CommandId == request.CommandId))
                .ShouldAllBe(x => !x.Applied);
        });
    }

    [Theory]
    [InlineData("OpenBusinessDay")]
    [InlineData("CloseBusinessDay")]
    public async Task Should_Reject_Permanently_Without_Running_When_Legacy_Business_Day_Command_Arrives(string commandName)
    {
        var request = await PrepareAsync();
        request.AggregateType = "BusinessDay";
        request.CommandName = commandName;

        var result = await GetRequiredService<ISyncCommandAppService>().SubmitAsync(request);

        result.Accepted.ShouldBeFalse();
        result.IsPermanentFailure.ShouldBeTrue();
        result.Error.ShouldBe(SyncErrorCodes.ReplayCashCommandRetired);
        await WithUnfilteredUow(async () =>
        {
            (await GetRequiredService<IRepository<BusinessDay, Guid>>().FindAsync(request.AggregateId)).ShouldBeNull();
            (await GetRequiredService<IRepository<SyncCommandInbox, Guid>>().GetListAsync(x => x.CommandId == request.CommandId))
                .ShouldAllBe(x => !x.Applied);
        });
    }

    [Fact]
    public async Task Kutu_gecici_retten_sonra_komutu_dead_letter_yapmadan_yeniden_denemeli()
    {
        var client = GetRequiredService<FakeSyncCommandClient>();
        client.Reset();
        await WithUow(async () =>
        {
            var repository = GetRequiredService<IRepository<SyncCommand, Guid>>();
            await repository.DeleteManyAsync(await repository.GetListAsync(), autoSave: true);
            await repository.InsertAsync(new SyncCommand(Guid.NewGuid(), SyncTestData.BranchId, 1, "Order",
                Guid.NewGuid(), "AddLine", 2, "{}", DateTime.UtcNow, null, null, null), autoSave: true);
        });
        client.Enqueue(SyncCommandSendResult.TransientFailure(SyncErrorCodes.ReplayExecutionFailed));

        var result = await GetRequiredService<SyncCommandDispatchService>().RunOnceAsync();

        result.IsBlocked.ShouldBeFalse();
        await WithUow(async () =>
        {
            var command = await GetRequiredService<IRepository<SyncCommand, Guid>>().FirstAsync(x => x.Seq == 1);
            command.Status.ShouldBe(SyncCommandStatus.Failed);
            command.NextAttemptAt.ShouldNotBeNull();
        });
    }

    private async Task<SubmitSyncCommandDto> PrepareAsync(bool assignBranch = true)
    {
        var branchId = Guid.NewGuid();
        var userId = Guid.NewGuid();
        Guid boxId = default;
        string credential = "";
        await WithUow(async () =>
        {
            await GetRequiredService<OrganizationUnitManager>().CreateAsync(
                new OrganizationUnit(branchId, $"Geçici ret şubesi {branchId:N}"));
            var user = new IdentityUser(userId, $"transient-{userId:N}", $"{userId:N}@test.local");
            if (assignBranch) user.AddOrganizationUnit(branchId);
            await GetRequiredService<IRepository<IdentityUser, Guid>>().InsertAsync(user, autoSave: true);
            await GetRequiredService<IRepository<PermissionGrant, Guid>>().InsertAsync(
                new PermissionGrant(Guid.NewGuid(), InventoryPermissions.StockCounts.Create, "U", userId.ToString()), autoSave: true);
            var box = await GetRequiredService<BranchBoxManager>().CreateAsync(branchId, "Geçici ret kutusu");
            boxId = box.Id;
        });
        string token = "";
        await WithUnfilteredUow(async () => token = await GetRequiredService<BranchBoxManager>().IssueEnrollmentTokenAsync(boxId));
        await WithUnfilteredUow(async () =>
        {
            var enrolled = await GetRequiredService<BranchBoxManager>().EnrollAsync(boxId, token);
            credential = enrolled.Credential;
        });
        var id = Guid.NewGuid();
        var time = DateTime.UtcNow.AddHours(-8);
        var source = JsonSerializer.SerializeToElement(new { id, countNumber = $"SAY-{id:N}"[..20] }, SyncReplayRegistry.JsonOptions);
        var payload = JsonSerializer.Serialize(new SyncInvocationPayload(
            new Dictionary<string, JsonElement> { ["input"] = JsonSerializer.SerializeToElement(new { isFullCount = true }) },
            source, 0, 0), SyncReplayRegistry.JsonOptions);
        return new SubmitSyncCommandDto
        {
            CommandId = Guid.NewGuid(), BoxId = boxId, Credential = credential, OrganizationUnitId = branchId,
            Seq = 1, AggregateId = id, AggregateType = "StockCount", CommandName = "CreateStockCount", PayloadVersion = 2,
            PayloadJson = payload, PayloadHash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(payload))),
            ActorUserId = userId, OccurredAt = time
        };
    }

    private async Task WithUow(Func<Task> action)
    {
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
