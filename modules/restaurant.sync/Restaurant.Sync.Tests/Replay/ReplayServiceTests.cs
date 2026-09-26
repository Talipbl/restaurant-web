using System;
using System.Collections.Generic;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Restaurant.Devices.Services;
using Restaurant.Shared.Data;
using Restaurant.Shared.Entities;
using Restaurant.Shared.Organizations;
using Restaurant.Shared.Permissions;
using Restaurant.Sync.Dtos;
using Restaurant.Sync.Entities;
using Restaurant.Sync.Replay;
using Restaurant.Sync.Services;
using Shouldly;
using Volo.Abp;
using Volo.Abp.Domain.Repositories;
using Volo.Abp.Data;
using Volo.Abp.Identity;
using Volo.Abp.PermissionManagement;
using Volo.Abp.Uow;
using Xunit;

namespace Restaurant.Sync.Tests.Replay;

public class ReplayServiceTests : SyncIntegrationTestBase
{
    [Fact]
    public async Task Kasa_acilisi_kimlik_zaman_ve_tekrar_teslim_korumali()
    {
        var request = await PrepareAsync();
        var service = GetRequiredService<ISyncCommandAppService>();
        var first = await service.SubmitAsync(request);
        first.Error.ShouldBeNull();
        first.Accepted.ShouldBeTrue();
        (await service.SubmitAsync(request)).IsDuplicate.ShouldBeTrue();
        request.Seq = 2;
        (await service.SubmitAsync(request)).Error.ShouldBe(SyncErrorCodes.ReplayConflict);
        await WithUow(async () =>
        {
            var session = await GetRequiredService<IRepository<CashSession, Guid>>().GetAsync(request.AggregateId);
            session.OpenedAt.ShouldBe(request.OccurredAt);
            session.OrganizationUnitId.ShouldBe(request.OrganizationUnitId);
            (await GetRequiredService<IRepository<SyncCommandInbox, Guid>>().GetCountAsync()).ShouldBe(1);
        });
        GetRequiredService<ICurrentOrganizationUnit>().Id.ShouldBeNull();
    }

    [Fact]
    public async Task Baska_sube_zarfi_domain_ve_inbox_olusturmamali()
    {
        var request = await PrepareAsync();
        request.OrganizationUnitId = Guid.NewGuid();
        (await GetRequiredService<ISyncCommandAppService>().SubmitAsync(request)).Error.ShouldBe(SyncErrorCodes.ReplayRejected);
        await WithUow(async () => (await GetRequiredService<IRepository<SyncCommandInbox, Guid>>().GetCountAsync()).ShouldBe(0));
    }

    [Fact]
    public async Task Eksik_oncul_komut_gecici_olarak_reddedilmeli()
    {
        var request = await PrepareAsync();
        ReplacePayload(request, previousCommittedSeq: 1);
        var result = await GetRequiredService<ISyncCommandAppService>().SubmitAsync(request);
        result.Error.ShouldBe(SyncErrorCodes.ReplaySequenceMismatch);
        result.IsPermanentFailure.ShouldBeFalse();
        await WithUow(async () => (await GetRequiredService<IRepository<SyncCommandInbox, Guid>>().GetCountAsync()).ShouldBe(0));
    }

    [Fact]
    public async Task Basarisiz_komut_sonraki_komutu_engellemeli()
    {
        var request = await PrepareAsync();
        await WithUow(async () =>
        {
            var failed = new SyncCommandInbox(Guid.NewGuid(), null, request.OrganizationUnitId, request.BoxId,
                Guid.NewGuid(), Guid.NewGuid(), 1, new string('C', 64), "{}", DateTime.UtcNow);
            failed.Fail(SyncErrorCodes.ReplayResultMismatch, DateTime.UtcNow);
            await GetRequiredService<IRepository<SyncCommandInbox, Guid>>().InsertAsync(failed, autoSave: true);
        });
        request.Seq = 2;
        ReplacePayload(request, previousCommittedSeq: 1);
        (await GetRequiredService<ISyncCommandAppService>().SubmitAsync(request)).Error.ShouldBe(SyncErrorCodes.ReplayBlocked);
        await WithUow(async () => (await GetRequiredService<IRepository<CashSession, Guid>>().GetCountAsync()).ShouldBe(0));
    }

    [Fact]
    public async Task Reddedilen_komut_neden_giderilince_ayni_inbox_satirinda_yeniden_denenebilmeli()
    {
        var request = await PrepareAsync(assignBranch: false);
        var service = GetRequiredService<ISyncCommandAppService>();

        (await service.SubmitAsync(request)).Error.ShouldBe(SyncErrorCodes.ReplayRejected);
        // Neden giderilmeden yeniden deneme: yeni satır açılmaz, deneme sayılır.
        (await service.SubmitAsync(request)).Error.ShouldBe(SyncErrorCodes.ReplayRejected);

        await WithUow(async () =>
        {
            var users = GetRequiredService<IRepository<IdentityUser, Guid>>();
            var user = await users.GetAsync(request.ActorUserId!.Value);
            user.AddOrganizationUnit(request.OrganizationUnitId);
            await users.UpdateAsync(user, autoSave: true);
        });
        var retried = await service.SubmitAsync(request);

        retried.Error.ShouldBeNull();
        retried.Accepted.ShouldBeTrue();
        await WithUow(async () =>
        {
            var inbox = await GetRequiredService<IRepository<SyncCommandInbox, Guid>>().GetListAsync();
            inbox.Count.ShouldBe(1);
            inbox[0].Applied.ShouldBeTrue();
            inbox[0].ErrorCode.ShouldBeNull();
            (await GetRequiredService<IRepository<CashSession, Guid>>().GetCountAsync()).ShouldBe(1);
        });
    }

    [Fact]
    public async Task Komut_kimligi_baska_subede_yeniden_kullanilirsa_acik_catisma_donmeli()
    {
        var first = await PrepareAsync();
        (await GetRequiredService<ISyncCommandAppService>().SubmitAsync(first)).Accepted.ShouldBeTrue();

        var second = await PrepareAsync();
        second.CommandId = first.CommandId;
        var result = await GetRequiredService<ISyncCommandAppService>().SubmitAsync(second);

        result.Error.ShouldBe(SyncErrorCodes.ReplayConflict);
        await WithUow(async () =>
        {
            (await GetRequiredService<IRepository<SyncCommandInbox, Guid>>().GetCountAsync()).ShouldBe(1);
            (await GetRequiredService<IRepository<CashSession, Guid>>().GetCountAsync()).ShouldBe(1);
        });
    }

    [Fact]
    public async Task Kaynak_sonucu_nesne_olmayan_payload_domaini_calistirmamali()
    {
        var request = await PrepareAsync();
        var current = JsonSerializer.Deserialize<SyncInvocationPayload>(request.PayloadJson, SyncReplayRegistry.JsonOptions)!;
        request.PayloadJson = JsonSerializer.Serialize(current with
        {
            SourceResult = JsonSerializer.SerializeToElement<object?>(null, SyncReplayRegistry.JsonOptions)
        }, SyncReplayRegistry.JsonOptions);
        request.PayloadHash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(request.PayloadJson)));

        var result = await GetRequiredService<ISyncCommandAppService>().SubmitAsync(request);

        result.Error.ShouldBe(SyncErrorCodes.ReplayInvalidPayload);
        await WithUow(async () =>
        {
            (await GetRequiredService<IRepository<SyncCommandInbox, Guid>>().GetCountAsync()).ShouldBe(0);
            (await GetRequiredService<IRepository<CashSession, Guid>>().GetCountAsync()).ShouldBe(0);
        });
    }

    private async Task<SubmitSyncCommandDto> PrepareAsync(decimal sourceFloat = 10, bool assignBranch = true)
    {
        var branchId = Guid.NewGuid();
        var userId = Guid.NewGuid();
        Guid boxId = default;
        string credential = "";
        await WithUow(async () =>
        {
            await GetRequiredService<OrganizationUnitManager>().CreateAsync(
                new OrganizationUnit(branchId, $"Replay şubesi {branchId:N}"));
            var user = new IdentityUser(userId, "replay-user", "replay@test.local");
            if (assignBranch) user.AddOrganizationUnit(branchId);
            await GetRequiredService<IRepository<IdentityUser, Guid>>().InsertAsync(user, autoSave: true);
            await GetRequiredService<IRepository<PermissionGrant, Guid>>().InsertAsync(
                new PermissionGrant(Guid.NewGuid(), SharedPermissions.CashSessions.Open, "U", userId.ToString()), autoSave: true);
            var box = await GetRequiredService<BranchBoxManager>().CreateAsync(branchId, "Replay kutusu");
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
        var source = JsonSerializer.SerializeToElement(new { id, status = 1, openingFloat = sourceFloat, openedAt = time }, SyncReplayRegistry.JsonOptions);
        var payload = JsonSerializer.Serialize(new SyncInvocationPayload(
            new Dictionary<string, JsonElement> { ["input"] = JsonSerializer.SerializeToElement(new { openingFloat = 10 }) },
            source, 0, 0), SyncReplayRegistry.JsonOptions);
        return new SubmitSyncCommandDto
        {
            CommandId = Guid.NewGuid(), BoxId = boxId, Credential = credential, OrganizationUnitId = branchId,
            Seq = 1, AggregateId = id, AggregateType = "CashSession", CommandName = "OpenCashSession", PayloadVersion = 2,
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

    private static void ReplacePayload(SubmitSyncCommandDto request, long previousCommittedSeq)
    {
        var current = JsonSerializer.Deserialize<SyncInvocationPayload>(request.PayloadJson, SyncReplayRegistry.JsonOptions)!;
        request.PayloadJson = JsonSerializer.Serialize(current with { PreviousCommittedSeq = previousCommittedSeq }, SyncReplayRegistry.JsonOptions);
        request.PayloadHash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(request.PayloadJson)));
    }
}
