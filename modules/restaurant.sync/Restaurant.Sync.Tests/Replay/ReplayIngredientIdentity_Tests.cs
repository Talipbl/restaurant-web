using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Restaurant.Devices.Entities;
using Restaurant.Devices.Services;
using Restaurant.Inventory;
using Restaurant.Inventory.Dtos.StockCountDtos;
using Restaurant.Inventory.Dtos.StockTransactionDtos;
using Restaurant.Inventory.Entities;
using Restaurant.Inventory.Services;
using Restaurant.Shared.Authority;
using Restaurant.Shared.Data;
using Restaurant.Shared.Entities;
using Restaurant.Shared.Organizations;
using Restaurant.Sync.Dtos;
using Restaurant.Sync.Entities;
using Restaurant.Sync.Services;
using Shouldly;
using Volo.Abp.Data;
using Volo.Abp.Domain.Repositories;
using Volo.Abp.Identity;
using Volo.Abp.Security.Claims;
using Volo.Abp.Uow;
using Xunit;

namespace Restaurant.Sync.Tests.Replay;

/// <summary>
/// Şube stok kartı (<see cref="Ingredient"/>) ilk hareket anında oluşur. Kutu ve
/// bulut replay'i aynı kodu ayrı veritabanlarında çalıştırır; kartın kimliği iki tarafta aynı
/// çıkmazsa kartı kimliğiyle taşıyan komutun sonucu bulutta tutmaz ve replay kalıcı reddedilir.
///
/// <para>
/// Kutu tarafı elle uydurulmaz: test host'u kutunun outbox modülünü de yükler, dolayısıyla
/// AppService kutudaki <c>SyncCommandInterceptor</c>'dan geçer ve komut outbox'a gerçekten
/// kaydedilir. Buluta gönderilen zarf bu kayıttan, kutunun gönderici istemcisiyle aynı biçimde
/// kurulur. Kutunun yerel satırları replay'den önce silinir; bulut onları hiç görmemiş olur
/// (ayrı veritabanı taklidi).
/// </para>
/// </summary>
public class ReplayIngredientIdentity_Tests : SyncIntegrationTestBase
{
    [Fact]
    public async Task Bootstrap_sonrasi_ilk_kez_olusan_stok_karti_kutuda_ve_bulutta_ayni_kimligi_almali()
    {
        var branch = await ArrangeBranchAsync();

        var (result, boxCardId) = await PurchaseOnBoxAndReplayAsync(branch);

        result.Error.ShouldBeNull();
        result.Accepted.ShouldBeTrue();
        await WithUnfilteredUow(async () =>
        {
            var cloudCard = await GetRequiredService<IRepository<Ingredient, Guid>>()
                .SingleAsync(x => x.IngredientDefinitionId == branch.DefinitionId && x.OrganizationUnitId == branch.BranchId);
            cloudCard.Id.ShouldBe(boxCardId);
        });
    }

    [Fact]
    public async Task Kartin_kimligiyle_yapilan_kismi_sayim_replay_de_kabul_edilmeli()
    {
        var branch = await ArrangeBranchAsync();
        var (purchase, cardId) = await PurchaseOnBoxAndReplayAsync(branch);
        purchase.Accepted.ShouldBeTrue();

        // KUTU: kısmi sayım kartın kimliğiyle açılır, başlatılır ve satırı girilir (üç ayrı istek).
        var counts = GetRequiredService<IStockCountAppService>();
        StockCountDto created = null!;
        var create = await OnBoxAsync(branch, async () => created = await counts.CreateAsync(
            new CreateStockCountDto { IsFullCount = false, IngredientIds = new List<Guid> { cardId } }));
        var start = await OnBoxAsync(branch, () => counts.StartAsync(created.Id));
        var line = await OnBoxAsync(branch, () => counts.SetLineActualQuantityAsync(created.Id, cardId,
            new SetStockCountLineActualQuantityDto { Quantity = 4m, UnitCode = "kg" }));
        await WithUnfilteredUow(() => DeleteAsync<StockCount>(x => x.Id == created.Id));

        // BULUT: üç komut kutunun sırasıyla replay edilir.
        var service = GetRequiredService<ISyncCommandAppService>();
        foreach (var command in new[] { create, start, line })
        {
            var result = await service.SubmitAsync(command);
            result.Error.ShouldBeNull(command.CommandName);
            result.Accepted.ShouldBeTrue(command.CommandName);
        }
    }

    private sealed record BranchFixture(Guid BranchId, Guid UserId, Guid BoxId, string Credential,
        Guid TerminalId, Guid DefinitionId);

    /// <summary>
    /// Bootstrap'tan sonra merkezde tanımlanan hammadde: tanım kutuya iner, şubede stok kartı yok.
    /// </summary>
    private async Task<BranchFixture> ArrangeBranchAsync()
    {
        var now = DateTime.Now;
        var branchId = Guid.NewGuid();
        var userId = Guid.NewGuid();
        Guid boxId = default, terminalId = default, definitionId = default;
        string credential = string.Empty;

        await WithUow(async () =>
        {
            await GetRequiredService<OrganizationUnitManager>().CreateAsync(
                new OrganizationUnit(branchId, $"Kart kimliği şubesi {branchId:N}"));
            var user = new IdentityUser(userId, $"replay-stock-{userId:N}", $"{userId:N}@test.local");
            user.AddOrganizationUnit(branchId);
            await GetRequiredService<IRepository<IdentityUser, Guid>>().InsertAsync(user, autoSave: true);

            var day = new BusinessDay(Guid.NewGuid(), branchId, DateOnly.FromDateTime(now),
                now.AddHours(-1), userId) { CreationTime = now.AddHours(-1) };
            using (AsCloudWrite())
            {
                await GetRequiredService<IRepository<BusinessDay, Guid>>().InsertAsync(day, autoSave: true);
            }

            var suffix = Guid.NewGuid().ToString("N")[..8];
            var definition = new IngredientDefinition(Guid.NewGuid(), $"Jalapeño {suffix}", $"JAL-{suffix}",
                new UnitOfMeasure("kg", "Kilogram", UnitType.Weight));
            await GetRequiredService<IRepository<IngredientDefinition, Guid>>().InsertAsync(definition, autoSave: true);
            definitionId = definition.Id;

            var box = await GetRequiredService<BranchBoxManager>().CreateAsync(branchId, $"Kart kutusu {suffix}");
            boxId = box.Id;
            var terminal = new HardwareTerminal(Guid.NewGuid(), branchId, box.Id, $"Kart terminali {suffix}");
            await GetRequiredService<IRepository<HardwareTerminal, Guid>>().InsertAsync(terminal, autoSave: true);
            terminalId = terminal.Id;
        });
        await WithUnfilteredUow(async () =>
        {
            var token = await GetRequiredService<BranchBoxManager>().IssueEnrollmentTokenAsync(boxId);
            credential = (await GetRequiredService<BranchBoxManager>().EnrollAsync(boxId, token)).Credential;
        });

        return new BranchFixture(branchId, userId, boxId, credential, terminalId, definitionId);
    }

    /// <summary>Şube ilk kez mal alır (kart kutuda açılır), komut buluta replay edilir.</summary>
    private async Task<(SubmitSyncCommandResultDto Result, Guid BoxCardId)> PurchaseOnBoxAndReplayAsync(BranchFixture branch)
    {
        List<StockTransactionDto> boxResult = null!;
        var command = await OnBoxAsync(branch, async () => boxResult = await GetRequiredService<IStockTransactionAppService>()
            .CreateAsync(new CreateStockTransactionDto
            {
                IngredientDefinitionId = branch.DefinitionId,
                Quantity = 5m,
                UnitCode = "kg",
                Type = (int)StockTransactionType.Purchase,
                UnitCost = 40m,
                ReferenceNumber = "IRS-345",
                Notes = "Kutuda ilk alış"
            }));
        var boxCardId = boxResult.Single().IngredientId;

        await WithUnfilteredUow(async () =>
        {
            await DeleteAsync<StockTransaction>(x => x.IngredientId == boxCardId);
            await DeleteAsync<StockBatch>(x => x.IngredientId == boxCardId);
            await DeleteAsync<IngredientCostHistory>(x => x.IngredientId == boxCardId);
            await DeleteAsync<Ingredient>(x => x.Id == boxCardId);
        });

        return (await GetRequiredService<ISyncCommandAppService>().SubmitAsync(command), boxCardId);
    }

    /// <summary>
    /// Kutunun tek bir isteği (şube sabit, yazma otoritesi şube, aktör ve terminal oturumdan).
    /// Dönüş, outbox'a kaydedilen komuttan kutunun gönderici istemcisinin kurduğu zarftır
    /// (bkz. <c>HttpSyncCommandClient</c>).
    /// </summary>
    private async Task<SubmitSyncCommandDto> OnBoxAsync(BranchFixture branch, Func<Task> action)
    {
        var current = GetRequiredService<ICurrentOrganizationUnit>();
        var previous = current.Id;
        current.Change(branch.BranchId);
        try
        {
            await WithUow(async () =>
            {
                using var authority = GetRequiredService<IWriteAuthorityContext>()
                    .Change(WriteAuthority.Branch(branch.BranchId));
                using var actor = GetRequiredService<ICurrentPrincipalAccessor>().Change(new ClaimsPrincipal(
                    new ClaimsIdentity(new[] { new Claim(AbpClaimTypes.UserId, branch.UserId.ToString()) }, "box-pin")));
                using var terminal = GetRequiredService<ICurrentTerminal>().Change(branch.TerminalId, null);
                await action();
            });
        }
        finally { current.Change(previous); }

        SyncCommand recorded = null!;
        await WithUnfilteredUow(async () =>
        {
            var query = await GetRequiredService<IRepository<SyncCommand, Guid>>().GetQueryableAsync();
            recorded = await query.Where(x => x.OrganizationUnitId == branch.BranchId)
                .OrderByDescending(x => x.Seq).FirstAsync();
        });

        return new SubmitSyncCommandDto
        {
            CommandId = recorded.Id,
            PayloadHash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(recorded.PayloadJson))),
            BoxId = branch.BoxId,
            Credential = branch.Credential,
            TenantId = recorded.TenantId,
            OrganizationUnitId = recorded.OrganizationUnitId,
            Seq = recorded.Seq,
            AggregateType = recorded.AggregateType,
            AggregateId = recorded.AggregateId,
            CommandName = recorded.CommandName,
            PayloadVersion = recorded.PayloadVersion,
            PayloadJson = recorded.PayloadJson,
            OccurredAt = recorded.OccurredAt,
            CatalogVersion = recorded.CatalogVersion,
            ActorUserId = recorded.ActorUserId,
            TerminalId = recorded.TerminalId,
            CausationCommandId = recorded.CausationCommandId
        };
    }

    private async Task DeleteAsync<T>(System.Linq.Expressions.Expression<Func<T, bool>> predicate)
        where T : class, Volo.Abp.Domain.Entities.IEntity<Guid>
    {
        var query = await GetRequiredService<IRepository<T, Guid>>().GetQueryableAsync();
        await query.IgnoreQueryFilters().Where(predicate).ExecuteDeleteAsync();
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
