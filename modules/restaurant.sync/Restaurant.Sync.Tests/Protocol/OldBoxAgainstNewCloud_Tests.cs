using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Restaurant.Devices.ChannelHealth;
using Restaurant.Devices.Entities;
using Restaurant.Devices.Identity;
using Restaurant.Devices.Services;
using Restaurant.Inventory;
using Restaurant.Inventory.Entities;
using Restaurant.Shared.Data;
using Restaurant.Shared.Entities;
using Restaurant.Shared.Organizations;
using Restaurant.Sync.BranchCommands;
using Restaurant.Sync.Configuration;
using Restaurant.Sync.Dtos;
using Restaurant.Sync.Entities;
using Restaurant.Sync.Protocol;
using Restaurant.Sync.Runtime;
using Restaurant.Sync.Services;
using Restaurant.Sync.Tests.Bootstrap;
using Restaurant.Sync.Tests.ConfigurationSync;
using Restaurant.Sync.Tests.DefinitionSync;
using Shouldly;
using System;
using System.Linq;
using System.Security.Claims;
using System.Text.Json;
using System.Threading.Tasks;
using Volo.Abp.Data;
using Volo.Abp.Domain.Repositories;
using Volo.Abp.Identity;
using Volo.Abp.Security.Claims;
using Volo.Abp.SettingManagement;
using Volo.Abp.Uow;
using Xunit;

namespace Restaurant.Sync.Tests.Protocol;

/// <summary>
/// Eski sözleşmeyle (protokol 1) çalışan kutu servisleri, bulutun protokolü bir ileri aldığı
/// (Current=2, MinSupported=1) aynı host'taki bulut servislerine bağlanır. İstekler köprü istemcilerinden JSON
/// üzerinden gider; kutu servislerinin kendileri değiştirilmeden çalışır.
/// </summary>
public class OldBoxAgainstNewCloud_Tests : SyncIntegrationTestBase
{
    private const string ManagedSetting = "Inventory.AllowNegativeStock";

    private readonly FakeBranchBoxIdentityStore _identityStore;
    private readonly FakeDefinitionSyncClient _definitionClient;
    private readonly FakeConfigurationSyncClient _configurationClient;
    private readonly DownstreamChannelStatus _channelStatus;

    public OldBoxAgainstNewCloud_Tests()
    {
        _identityStore = GetRequiredService<FakeBranchBoxIdentityStore>();
        _definitionClient = GetRequiredService<FakeDefinitionSyncClient>();
        _configurationClient = GetRequiredService<FakeConfigurationSyncClient>();
        _channelStatus = GetRequiredService<DownstreamChannelStatus>();

        _identityStore.Reset();
        _definitionClient.Reset();
        _configurationClient.Reset();
    }

    [Fact]
    public async Task Bulut_bir_ust_surumdeyken_eski_kutunun_tanim_turu_uctan_uca_tamamlanir()
    {
        SetCloudRange(SyncProtocolChannel.Definition, current: 2, minSupported: 1);
        var (boxId, credential) = await ProvisionBoxAsync();
        await EnableAsync(SyncSettings.DefinitionSyncEnabled);
        var definition = await SeedDefinitionAsync();
        var bridge = new CloudBridgeDefinitionSyncClient(GetRequiredService<IServiceScopeFactory>(), boxId, credential);
        _definitionClient.ForwardTo(bridge);

        var result = await GetRequiredService<DefinitionSyncService>().RunOnceAsync();

        result.IsSuccess.ShouldBeTrue(result.Error);
        result.IsBoxOutdated.ShouldBeFalse();
        bridge.LastRequestProtocolVersion.ShouldBe(1);
        var state = await ReadStateAsync<DefinitionSyncState>();
        state.AppliedHash.ShouldNotBeNullOrEmpty();
        state.ConsecutiveFailureCount.ShouldBe(0);
        await WithUnitOfWorkAsync(async () =>
            (await GetRequiredService<IRepository<IngredientDefinition, Guid>>().FindAsync(definition.Id))
                .ShouldNotBeNull());
    }

    [Fact]
    public async Task Bulut_bir_ust_surumdeyken_eski_kutunun_yapilandirma_turu_uctan_uca_tamamlanir_ve_ozet_tutar()
    {
        SetCloudRange(SyncProtocolChannel.Configuration, current: 2, minSupported: 1);
        var (boxId, credential) = await ProvisionBoxAsync();
        await EnableAsync(SyncSettings.ConfigurationSyncEnabled);
        await EnableAsync(ManagedSetting);
        var bridge = new CloudBridgeConfigurationSyncClient(GetRequiredService<IServiceScopeFactory>(), boxId, credential);
        _configurationClient.ForwardTo(bridge);

        var result = await GetRequiredService<ConfigurationSyncService>().RunOnceAsync();

        result.IsSuccess.ShouldBeTrue(result.Error);
        result.IsBoxOutdated.ShouldBeFalse();
        bridge.LastRequestProtocolVersion.ShouldBe(1);

        // Kutu özeti kendi sürümüyle yeniden hesaplayıp doğruladı: eşitleme noktası ilerledi ve bulut
        // aynı özeti kutunun sürümüyle üretiyor ("değişmedi" yanıtı).
        var state = await ReadStateAsync<ConfigurationSyncState>();
        state.AppliedHash.ShouldNotBeNullOrEmpty();
        state.LastSuccessAt.ShouldNotBeNull();
        var again = await bridge.FetchAsync(state.AppliedHash);
        again.IsUnchanged.ShouldBeTrue();
        again.ProtocolVersion.ShouldBe(1);
    }

    [Fact]
    public async Task Bulut_bir_ust_surumdeyken_eski_kutunun_merkez_komut_turu_uctan_uca_tamamlanir()
    {
        SetCloudRange(SyncProtocolChannel.BranchCommand, current: 2, minSupported: 1);
        var branch = await ArrangeBranchAsync();
        var commandId = await EnqueueAsync(branch);
        var bridge = new CloudBridgeBranchCommandClient(
            GetRequiredService<IServiceScopeFactory>(), branch.BoxId, branch.Credential);

        var execution = await ExecuteOnBoxAsync(branch, bridge);

        execution.Error.ShouldBeNull();
        bridge.LastRequestProtocolVersion.ShouldBe(1);
        (await ReadOrderAsync(branch.OrderId)).Status.ShouldBe(PurchaseOrderStatus.Closed);
        (await ReadCommandAsync(commandId)).Status.ShouldBe(BranchCommandStatus.AwaitingReplay);
    }

    [Fact]
    public async Task Aralik_altindaki_eski_kutu_uctan_uca_kutu_guncellenmeli_hatasi_alir_ve_yerel_veri_degismez()
    {
        SetCloudRange(SyncProtocolChannel.Definition, current: 3, minSupported: 2);
        SetCloudRange(SyncProtocolChannel.Configuration, current: 3, minSupported: 2);
        SetCloudRange(SyncProtocolChannel.BranchCommand, current: 3, minSupported: 2);
        var (boxId, credential) = await ProvisionBoxAsync();
        await EnableAsync(SyncSettings.DefinitionSyncEnabled);
        await EnableAsync(SyncSettings.ConfigurationSyncEnabled);
        await EnableAsync(SyncSettings.InventoryCommandRoutingEnabled);
        var definition = await SeedDefinitionAsync();
        var scopeFactory = GetRequiredService<IServiceScopeFactory>();
        _definitionClient.ForwardTo(new CloudBridgeDefinitionSyncClient(scopeFactory, boxId, credential));
        _configurationClient.ForwardTo(new CloudBridgeConfigurationSyncClient(scopeFactory, boxId, credential));

        var definitionResult = await GetRequiredService<DefinitionSyncService>().RunOnceAsync();
        var configurationResult = await GetRequiredService<ConfigurationSyncService>().RunOnceAsync();
        var commandResult = await new BranchCommandExecutionService(
            scopeFactory,
            new CloudBridgeBranchCommandClient(scopeFactory, boxId, credential),
            GetRequiredService<InventoryBranchCommandRegistry>(),
            Options.Create(new BranchCommandOptions
            {
                OrganizationUnitId = SyncTestData.BranchId,
                CloudBaseUrl = "https://bulut.test"
            }),
            _channelStatus).RunOnceAsync();

        definitionResult.ErrorCode.ShouldBe(SyncErrorCodes.ProtocolBoxOutdated);
        configurationResult.ErrorCode.ShouldBe(SyncErrorCodes.ProtocolBoxOutdated);
        commandResult.Error.ShouldBe(SyncErrorCodes.ProtocolBoxOutdated);
        _channelStatus.Get(BranchBoxChannel.Definitions).IsBoxOutdated.ShouldBeTrue();
        _channelStatus.Get(BranchBoxChannel.Configuration).IsBoxOutdated.ShouldBeTrue();
        _channelStatus.Get(BranchBoxChannel.StockCommands).IsBoxOutdated.ShouldBeTrue();

        // Kutunun yerel verisi ve eşitleme noktaları değişmedi.
        (await ReadStateAsync<DefinitionSyncState>()).AppliedHash.ShouldBeNull();
        (await ReadStateAsync<ConfigurationSyncState>()).AppliedHash.ShouldBeNull();
        await WithUnitOfWorkAsync(async () =>
            (await GetRequiredService<IRepository<IngredientDefinition, Guid>>().GetAsync(definition.Id))
                .Name.ShouldBe(definition.Name));
    }

    private void SetCloudRange(string channel, int current, int minSupported) =>
        GetRequiredService<IOptions<SyncProtocolOptions>>().Value.Channels[channel] =
            new SyncProtocolRange(current, minSupported);

    private Task EnableAsync(string settingName) => WithUnitOfWorkAsync(() =>
        GetRequiredService<ISettingManager>().SetAsync(
            settingName, "true", ConfigurationSyncConsts.TenantProviderName, providerKey: null, forceToSet: true));

    /// <summary>Bulutta kayıtlı kutu; kutunun kimlik deposu aynı kimlik bilgisini taşır.</summary>
    private async Task<(Guid BoxId, string Credential)> ProvisionBoxAsync()
    {
        var boxManager = GetRequiredService<BranchBoxManager>();
        var result = (Guid.Empty, string.Empty);
        await WithUnitOfWorkAsync(async () =>
        {
            var box = await boxManager.CreateAsync(SyncTestData.BranchId, "Eski kutu");
            var token = await boxManager.IssueEnrollmentTokenAsync(box.Id);
            var (enrolled, credential) = await boxManager.EnrollAsync(box.Id, token);
            await ActivateBoxForTestAsync(box.Id);
            result = (enrolled.Id, credential);
        });

        _identityStore.Identity = new BranchBoxIdentity
        {
            BoxId = result.Item1,
            TenantId = Guid.Empty,
            OrganizationUnitId = SyncTestData.BranchId,
            Credential = result.Item2,
            ProvisionedAt = DateTime.UtcNow
        };

        return result;
    }

    private async Task<IngredientDefinition> SeedDefinitionAsync()
    {
        var definition = new IngredientDefinition(
            Guid.NewGuid(), "Eski kutu tanımı", $"REST349-{Guid.NewGuid():N}"[..16], UnitOfMeasure.Kilogram);
        await WithUnitOfWorkAsync(async () =>
            await GetRequiredService<IRepository<IngredientDefinition, Guid>>().InsertAsync(definition, autoSave: true));

        return definition;
    }

    private async Task<TState> ReadStateAsync<TState>()
        where TState : class, Volo.Abp.Domain.Entities.IEntity<Guid>, IMultiOrganizationUnit
    {
        TState state = null!;
        await WithUnitOfWorkAsync(async () =>
            state = (await GetRequiredService<IRepository<TState, Guid>>().GetQueryableAsync())
                .Single(x => x.OrganizationUnitId == SyncTestData.BranchId));
        return state;
    }

    /* ========================================
     * MERKEZ KOMUTU KURULUMU
     * (ReplayPurchaseOrder_Tests ile aynı kurulum; orada özel olduğu için burada yinelenir.)
     * ======================================== */

    private sealed record BranchFixture(Guid BranchId, Guid UserId, Guid BoxId, string Credential, Guid OrderId);

    private async Task<BranchFixture> ArrangeBranchAsync()
    {
        var now = DateTime.Now;
        var branchId = Guid.NewGuid();
        var userId = Guid.NewGuid();
        var suffix = Guid.NewGuid().ToString("N")[..8];
        Guid boxId = default, definitionId = default, orderId = default;
        string credential = string.Empty;

        await WithUow(async () =>
        {
            await GetRequiredService<OrganizationUnitManager>().CreateAsync(
                new OrganizationUnit(branchId, $"Eski kutu şubesi {branchId:N}"));
            var user = new IdentityUser(userId, $"ok-{userId:N}", $"{userId:N}@test.local");
            user.AddOrganizationUnit(branchId);
            await GetRequiredService<IRepository<IdentityUser, Guid>>().InsertAsync(user, autoSave: true);

            var day = new BusinessDay(Guid.NewGuid(), branchId, DateOnly.FromDateTime(now),
                now.AddHours(-1), userId) { CreationTime = now.AddHours(-1) };
            using (AsCloudWrite())
            {
                await GetRequiredService<IRepository<BusinessDay, Guid>>().InsertAsync(day, autoSave: true);
            }

            var definition = new IngredientDefinition(Guid.NewGuid(), $"Domates {suffix}", $"DOM-{suffix}",
                new UnitOfMeasure("kg", "Kilogram", UnitType.Weight));
            await GetRequiredService<IRepository<IngredientDefinition, Guid>>().InsertAsync(definition, autoSave: true);
            definitionId = definition.Id;

            var box = await GetRequiredService<BranchBoxManager>().CreateAsync(branchId, $"Eski kutu {suffix}");
            boxId = box.Id;
            var terminal = new HardwareTerminal(Guid.NewGuid(), branchId, box.Id, $"Terminal {suffix}");
            await GetRequiredService<IRepository<HardwareTerminal, Guid>>().InsertAsync(terminal, autoSave: true);
        });
        // Satınalma siparişi, transfer ve mal kabul kutudan olay olarak akar; buluttaki hazırlık olay yazmaz.
        using (AsCloudWrite())
        await WithUow(async () =>
        {
            var supplier = new Supplier(Guid.NewGuid(), $"Tedarikçi {suffix}", "1234567890", $"SUP-{suffix}");
            await GetRequiredService<IRepository<Supplier, Guid>>().InsertAsync(supplier, autoSave: true);

            var order = new PurchaseOrder(Guid.NewGuid(), branchId, supplier.Id, $"PO-{suffix}", now, "TRY");
            order.AddLine(definitionId, 10m, "kg", 20m, 1m);
            order.SubmitForApproval();
            order.Approve(userId, now);
            order.MarkAsSent();
            await GetRequiredService<IRepository<PurchaseOrder, Guid>>().InsertAsync(order, autoSave: true);
            orderId = order.Id;
        });

        var manager = GetRequiredService<BranchBoxManager>();
        await WithUnfilteredUow(async () =>
        {
            var token = await manager.IssueEnrollmentTokenAsync(boxId);
            credential = (await manager.EnrollAsync(boxId, token)).Credential;
            await ActivateBoxForTestAsync(boxId);
        });
        await WithUnfilteredUow(() => GetRequiredService<BranchOperationStateManager>()
            .AssignBranchAuthorityAsync(branchId, boxId));
        await WithUow(() => GetRequiredService<ISettingManager>().SetAsync(
            SyncSettings.InventoryCommandRoutingEnabled, "true",
            ConfigurationSyncConsts.TenantProviderName, providerKey: null, forceToSet: true));

        return new BranchFixture(branchId, userId, boxId, credential, orderId);
    }

    private async Task<Guid> EnqueueAsync(BranchFixture branch)
    {
        Guid commandId = default;
        await WithUow(async () =>
        {
            GetRequiredService<IOrganizationUnitScopeProvider>()
                .CommitAccessibleOrganizationUnitIds(new[] { branch.BranchId });
            using var actor = GetRequiredService<ICurrentPrincipalAccessor>().Change(new ClaimsPrincipal(
                new ClaimsIdentity(new[] { new Claim(AbpClaimTypes.UserId, branch.UserId.ToString()) }, "portal")));

            var payload = JsonSerializer.Serialize(new BranchCommandInvocationDto
            {
                Arguments = { ["id"] = JsonSerializer.SerializeToElement(branch.OrderId) }
            }, new JsonSerializerOptions(JsonSerializerDefaults.Web));

            commandId = (await GetRequiredService<IBranchCommandAppService>().EnqueueAsync(new EnqueueBranchCommandDto
            {
                OrganizationUnitId = branch.BranchId,
                CommandName = InventoryBranchCommandNames.ClosePurchaseOrder,
                PayloadJson = payload,
                IdempotencyKey = Guid.NewGuid().ToString("N"),
                AggregateId = branch.OrderId
            })).Id;
        });
        return commandId;
    }

    private Task<BranchCommandExecutionResult> ExecuteOnBoxAsync(BranchFixture branch, IBranchCommandClient client) =>
        new BranchCommandExecutionService(
            GetRequiredService<IServiceScopeFactory>(),
            client,
            GetRequiredService<InventoryBranchCommandRegistry>(),
            Options.Create(new BranchCommandOptions
            {
                OrganizationUnitId = branch.BranchId,
                CloudBaseUrl = "https://bulut.test"
            }),
            _channelStatus).RunOnceAsync();

    private async Task<PurchaseOrder> ReadOrderAsync(Guid orderId)
    {
        PurchaseOrder order = null!;
        await WithUnfilteredUow(async () =>
            order = await GetRequiredService<IRepository<PurchaseOrder, Guid>>().GetAsync(orderId, includeDetails: true));
        return order;
    }

    private async Task<BranchCommand> ReadCommandAsync(Guid commandId)
    {
        BranchCommand command = null!;
        await WithUnfilteredUow(async () =>
            command = await GetRequiredService<IRepository<BranchCommand, Guid>>().GetAsync(commandId));
        return command;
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
