using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Restaurant.Devices.ChannelHealth;
using Restaurant.Devices.Services;
using Restaurant.Sync.BranchCommands;
using Restaurant.Sync.Configuration;
using Restaurant.Sync.Definition;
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
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Volo.Abp.Domain.Repositories;
using Volo.Abp.SettingManagement;
using Xunit;

namespace Restaurant.Sync.Tests.Protocol;

/// <summary>
/// Bulutun aşağı kanallarda kutunun protokol sürümünü aralıkla kontrol etmesi. Test host'unda
/// bulutun aralığı [Current, MinSupported] olarak kurulur, istek eski sürümlü kutudan gelir.
/// </summary>
public class DownstreamProtocolRange_Tests : SyncIntegrationTestBase
{
    private const int BoxVersion = 1;

    private readonly BranchBoxManager _boxManager;
    private readonly ISettingManager _settingManager;
    private readonly FakeBranchBoxIdentityStore _identityStore;
    private readonly FakeDefinitionSyncClient _definitionClient;
    private readonly FakeConfigurationSyncClient _configurationClient;
    private readonly DownstreamChannelStatus _channelStatus;

    public DownstreamProtocolRange_Tests()
    {
        _boxManager = GetRequiredService<BranchBoxManager>();
        _settingManager = GetRequiredService<ISettingManager>();
        _identityStore = GetRequiredService<FakeBranchBoxIdentityStore>();
        _definitionClient = GetRequiredService<FakeDefinitionSyncClient>();
        _configurationClient = GetRequiredService<FakeConfigurationSyncClient>();
        _channelStatus = GetRequiredService<DownstreamChannelStatus>();

        _identityStore.Reset();
        _definitionClient.Reset();
        _configurationClient.Reset();
        _identityStore.Provision(Guid.NewGuid(), SyncTestData.BranchId, activationPending: false);
    }

    /* ========================================
     * KUTU TARAFI
     * ======================================== */

    [Fact]
    public async Task Aralik_altindaki_kutu_kutu_guncellenmeli_hatasi_alir()
    {
        _definitionClient.Enqueue(new DefinitionSyncBatchDto
        {
            Accepted = false, ProtocolVersion = DefinitionSyncConsts.ProtocolVersion + 1, ServerTime = DateTime.UtcNow
        });
        _configurationClient.Enqueue(new ConfigurationSnapshotDto
        {
            Accepted = false, ProtocolVersion = ConfigurationSyncConsts.ProtocolVersion + 1, ServerTime = DateTime.UtcNow
        });

        var definition = await GetRequiredService<DefinitionSyncService>().RunOnceAsync();
        var configuration = await GetRequiredService<ConfigurationSyncService>().RunOnceAsync();
        var command = await PullCommandsAsync(new RejectingBranchCommandClient(BranchCommandConsts.ProtocolVersion + 1));

        definition.IsBoxOutdated.ShouldBeTrue();
        definition.ErrorCode.ShouldBe(SyncErrorCodes.ProtocolBoxOutdated);
        configuration.IsBoxOutdated.ShouldBeTrue();
        configuration.ErrorCode.ShouldBe(SyncErrorCodes.ProtocolBoxOutdated);
        command.Error.ShouldBe(SyncErrorCodes.ProtocolBoxOutdated);
        _channelStatus.Get(BranchBoxChannel.Definitions).IsBoxOutdated.ShouldBeTrue();
        _channelStatus.Get(BranchBoxChannel.Configuration).IsBoxOutdated.ShouldBeTrue();
        _channelStatus.Get(BranchBoxChannel.StockCommands).IsBoxOutdated.ShouldBeTrue();
    }

    [Fact]
    public async Task Bulut_kutudan_eski_sozlesmedeyse_kutu_guncellenmeli_denmez()
    {
        _definitionClient.Enqueue(new DefinitionSyncBatchDto
        {
            Accepted = false, ProtocolVersion = DefinitionSyncConsts.ProtocolVersion - 1, ServerTime = DateTime.UtcNow
        });

        var definition = await GetRequiredService<DefinitionSyncService>().RunOnceAsync();

        definition.IsProtocolMismatch.ShouldBeTrue();
        definition.IsBoxOutdated.ShouldBeFalse();
        definition.ErrorCode.ShouldBeNull();
        _channelStatus.Get(BranchBoxChannel.Definitions).IsBoxOutdated.ShouldBeFalse();
    }

    [Fact]
    public async Task Kutu_guncellenmeli_durumu_servis_tarafindan_yazilir_ve_basarili_turda_temizlenir()
    {
        _definitionClient.Enqueue(new DefinitionSyncBatchDto
        {
            Accepted = false, ProtocolVersion = DefinitionSyncConsts.ProtocolVersion + 1, ServerTime = DateTime.UtcNow
        });
        _configurationClient.Enqueue(new ConfigurationSnapshotDto
        {
            Accepted = false, ProtocolVersion = ConfigurationSyncConsts.ProtocolVersion + 1, ServerTime = DateTime.UtcNow
        });
        await GetRequiredService<DefinitionSyncService>().RunOnceAsync();
        await GetRequiredService<ConfigurationSyncService>().RunOnceAsync();
        await PullCommandsAsync(new RejectingBranchCommandClient(BranchCommandConsts.ProtocolVersion + 1));

        // Bulut aralığı kutuyu kabul edecek şekilde değişti: kanal kapalı olsa bile tur kabul edilmiştir.
        _definitionClient.Enqueue(new DefinitionSyncBatchDto
        {
            Accepted = true, IsEnabled = false, ServerTime = DateTime.UtcNow
        });
        _configurationClient.Enqueue(new ConfigurationSnapshotDto
        {
            Accepted = true, IsEnabled = false, ServerTime = DateTime.UtcNow
        });
        await GetRequiredService<DefinitionSyncService>().RunOnceAsync();
        await GetRequiredService<ConfigurationSyncService>().RunOnceAsync();
        await PullCommandsAsync(new IdleBranchCommandClient());

        _channelStatus.Get(BranchBoxChannel.Definitions).IsBoxOutdated.ShouldBeFalse();
        _channelStatus.Get(BranchBoxChannel.Configuration).IsBoxOutdated.ShouldBeFalse();
        _channelStatus.Get(BranchBoxChannel.StockCommands).IsBoxOutdated.ShouldBeFalse();
    }

    [Fact]
    public async Task Aralik_altinda_kutunun_yerel_verisi_degismez()
    {
        const string managedSetting = "Inventory.AllowNegativeStock";
        _configurationClient.Enqueue(FakeConfigurationSyncClient.Snapshot(
            DateTime.UtcNow,
            settings: new List<ConfigurationSettingDto> { new() { Name = managedSetting, Value = "true" } }));
        (await GetRequiredService<ConfigurationSyncService>().RunOnceAsync()).IsSuccess.ShouldBeTrue();
        var before = await ReadConfigurationStateAsync();

        _configurationClient.Enqueue(new ConfigurationSnapshotDto
        {
            Accepted = false, ProtocolVersion = ConfigurationSyncConsts.ProtocolVersion + 1, ServerTime = DateTime.UtcNow
        });
        var rejected = await GetRequiredService<ConfigurationSyncService>().RunOnceAsync();

        rejected.IsBoxOutdated.ShouldBeTrue();
        var after = await ReadConfigurationStateAsync();
        after.AppliedHash.ShouldBe(before.AppliedHash);
        after.LastSyncedVersion.ShouldBe(before.LastSyncedVersion);
        await WithUnitOfWorkAsync(async () =>
            (await _settingManager.GetOrNullAsync(
                managedSetting, ConfigurationSyncConsts.TenantProviderName, null)).ShouldBe("true"));
    }

    private async Task<BranchCommandExecutionResult> PullCommandsAsync(IBranchCommandClient client) =>
        await new BranchCommandExecutionService(
            GetRequiredService<IServiceScopeFactory>(),
            client,
            GetRequiredService<InventoryBranchCommandRegistry>(),
            Options.Create(new BranchCommandOptions
            {
                OrganizationUnitId = SyncTestData.BranchId,
                CloudBaseUrl = "https://bulut.test"
            }),
            _channelStatus).RunOnceAsync();

    private async Task<ConfigurationSyncState> ReadConfigurationStateAsync()
    {
        ConfigurationSyncState state = null!;
        await WithUnitOfWorkAsync(async () =>
        {
            var query = await GetRequiredService<IRepository<ConfigurationSyncState, Guid>>().GetQueryableAsync();
            state = query.Single(x => x.OrganizationUnitId == SyncTestData.BranchId);
        });
        return state;
    }

    private sealed class RejectingBranchCommandClient : IBranchCommandClient
    {
        private readonly int _cloudProtocolVersion;

        public RejectingBranchCommandClient(int cloudProtocolVersion) => _cloudProtocolVersion = cloudProtocolVersion;

        public Task<BranchCommandEnvelopeDto> PullAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult(new BranchCommandEnvelopeDto { Accepted = false, ProtocolVersion = _cloudProtocolVersion });

        public Task ReportAsync(ReportBranchCommandOutcomeDto input, CancellationToken cancellationToken = default) =>
            Task.CompletedTask;
    }

    private sealed class IdleBranchCommandClient : IBranchCommandClient
    {
        public Task<BranchCommandEnvelopeDto> PullAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult(new BranchCommandEnvelopeDto { Accepted = true });

        public Task ReportAsync(ReportBranchCommandOutcomeDto input, CancellationToken cancellationToken = default) =>
            Task.CompletedTask;
    }

    /* ========================================
     * BULUT TARAFI
     * ======================================== */

    [Fact]
    public async Task Bulut_bir_ust_surumdeyken_eski_kutunun_tanim_turu_tamamlanir()
    {
        SetCloudRange(SyncProtocolChannel.Definition, current: 2, minSupported: 1);
        var (boxId, credential) = await ProvisionBoxAsync();
        await EnableAsync(SyncSettings.DefinitionSyncEnabled);

        var result = await GetRequiredService<IDefinitionSyncAppService>().GetDefinitionsAsync(
            DefinitionRequest(boxId, credential, BoxVersion));

        result.Accepted.ShouldBeTrue();
        result.IsEnabled.ShouldBeTrue();
        result.ProtocolVersion.ShouldBe(BoxVersion);
        result.Hash.ShouldNotBeNullOrWhiteSpace();
        result.Content.ShouldNotBeEmpty();
    }

    [Fact]
    public async Task Bulut_bir_ust_surumdeyken_eski_kutunun_yapilandirma_turu_tamamlanir()
    {
        SetCloudRange(SyncProtocolChannel.Configuration, current: 2, minSupported: 1);
        var (boxId, credential) = await ProvisionBoxAsync();
        await EnableAsync(SyncSettings.ConfigurationSyncEnabled);

        var result = await GetRequiredService<IConfigurationSyncAppService>().GetConfigurationAsync(
            ConfigurationRequest(boxId, credential, BoxVersion));

        result.Accepted.ShouldBeTrue();
        result.IsEnabled.ShouldBeTrue();
        result.ProtocolVersion.ShouldBe(BoxVersion);
        result.Hash.ShouldNotBeNullOrWhiteSpace();
    }

    [Fact]
    public async Task Bulut_bir_ust_surumdeyken_eski_kutu_merkez_komutunu_ceker()
    {
        SetCloudRange(SyncProtocolChannel.BranchCommand, current: 2, minSupported: 1);
        var (boxId, credential) = await ProvisionBoxAsync();
        await EnableAsync(SyncSettings.InventoryCommandRoutingEnabled);
        var commandId = await QueueCommandAsync(boxId);

        var envelope = await GetRequiredService<IBranchCommandAppService>().PullAsync(
            PullRequest(boxId, credential, BoxVersion));

        envelope.Accepted.ShouldBeTrue();
        envelope.CommandId.ShouldBe(commandId);
        // Kutu zarfın sürümünü kendi sürümüyle eşitlik kontrolünden geçirir.
        envelope.ProtocolVersion.ShouldBe(BoxVersion);
    }

    [Fact]
    public async Task Bos_komut_cekisi_de_kutunun_surumuyle_yanitlanir()
    {
        SetCloudRange(SyncProtocolChannel.BranchCommand, current: 2, minSupported: 1);
        var (boxId, credential) = await ProvisionBoxAsync();
        await EnableAsync(SyncSettings.InventoryCommandRoutingEnabled);

        var envelope = await GetRequiredService<IBranchCommandAppService>().PullAsync(
            PullRequest(boxId, credential, BoxVersion));

        envelope.Accepted.ShouldBeTrue();
        envelope.CommandId.ShouldBeNull();
        envelope.ProtocolVersion.ShouldBe(BoxVersion);
    }

    [Fact]
    public async Task Aralik_altindaki_kutu_reddedilir_ve_bulut_surumunu_bildirir()
    {
        SetCloudRange(SyncProtocolChannel.Definition, current: 3, minSupported: 2);
        SetCloudRange(SyncProtocolChannel.Configuration, current: 3, minSupported: 2);
        SetCloudRange(SyncProtocolChannel.BranchCommand, current: 3, minSupported: 2);
        var (boxId, credential) = await ProvisionBoxAsync();
        await EnableAsync(SyncSettings.DefinitionSyncEnabled);
        await EnableAsync(SyncSettings.ConfigurationSyncEnabled);
        await EnableAsync(SyncSettings.InventoryCommandRoutingEnabled);
        await QueueCommandAsync(boxId);

        var definition = await GetRequiredService<IDefinitionSyncAppService>().GetDefinitionsAsync(
            DefinitionRequest(boxId, credential, BoxVersion));
        var configuration = await GetRequiredService<IConfigurationSyncAppService>().GetConfigurationAsync(
            ConfigurationRequest(boxId, credential, BoxVersion));
        var command = await GetRequiredService<IBranchCommandAppService>().PullAsync(
            PullRequest(boxId, credential, BoxVersion));

        definition.Accepted.ShouldBeFalse();
        definition.ProtocolVersion.ShouldBe(3);
        definition.Content.ShouldBeEmpty();
        configuration.Accepted.ShouldBeFalse();
        configuration.ProtocolVersion.ShouldBe(3);
        configuration.Hash.ShouldBeEmpty();
        command.Accepted.ShouldBeFalse();
        command.ProtocolVersion.ShouldBe(3);
        command.CommandId.ShouldBeNull();
    }

    [Fact]
    public async Task Aralik_ustundeki_kutu_reddedilir_ve_bulut_surumunu_bildirir()
    {
        SetCloudRange(SyncProtocolChannel.Definition, current: 2, minSupported: 1);
        var (boxId, credential) = await ProvisionBoxAsync();
        await EnableAsync(SyncSettings.DefinitionSyncEnabled);

        var result = await GetRequiredService<IDefinitionSyncAppService>().GetDefinitionsAsync(
            DefinitionRequest(boxId, credential, protocolVersion: 3));

        result.Accepted.ShouldBeFalse();
        result.ProtocolVersion.ShouldBe(2);
        result.Content.ShouldBeEmpty();
    }

    [Fact]
    public async Task Farkli_protokol_surumunde_yapilandirma_ozeti_tutar()
    {
        SetCloudRange(SyncProtocolChannel.Configuration, current: 2, minSupported: 1);
        var (boxId, credential) = await ProvisionBoxAsync();
        await EnableAsync(SyncSettings.ConfigurationSyncEnabled);
        await WithUnitOfWorkAsync(() => _settingManager.SetAsync(
            "Inventory.AllowNegativeStock", "true", ConfigurationSyncConsts.TenantProviderName,
            providerKey: null, forceToSet: true));

        var snapshot = await GetRequiredService<IConfigurationSyncAppService>().GetConfigurationAsync(
            ConfigurationRequest(boxId, credential, BoxVersion));

        snapshot.Settings.ShouldNotBeEmpty();
        // Kutu özeti kendi sürümüyle yeniden hesaplar: bulut da kutunun sürümüyle hesaplamış olmalı.
        snapshot.Hash.ShouldBe(ConfigurationSnapshotHasher.Compute(snapshot));
        snapshot.Hash.ShouldBe(ConfigurationSnapshotHasher.Compute(snapshot, BoxVersion));
        snapshot.Hash.ShouldNotBe(ConfigurationSnapshotHasher.Compute(snapshot, protocolVersion: 2));
    }
    /// <summary>
    /// Aralıktaki kutu yalnız kimlik doğrulamasında reddedilirse "kutu güncellenmeli" almaz: bulut bu
    /// retlerde kendi sürümünü değil kutununkini döner.
    /// </summary>
    [Fact]
    public async Task Araliktaki_kutu_kimlik_retinde_kutu_guncellenmeli_almaz()
    {
        SetCloudRange(SyncProtocolChannel.Definition, current: 2, minSupported: 1);
        SetCloudRange(SyncProtocolChannel.Configuration, current: 2, minSupported: 1);
        SetCloudRange(SyncProtocolChannel.BranchCommand, current: 2, minSupported: 1);
        var (boxId, _) = await ProvisionBoxAsync();
        await EnableAsync(SyncSettings.DefinitionSyncEnabled);
        await EnableAsync(SyncSettings.ConfigurationSyncEnabled);
        await EnableAsync(SyncSettings.InventoryCommandRoutingEnabled);
        var scopeFactory = GetRequiredService<IServiceScopeFactory>();
        const string wrongCredential = "yanlis-sir";
        _definitionClient.ForwardTo(new CloudBridgeDefinitionSyncClient(scopeFactory, boxId, wrongCredential));
        _configurationClient.ForwardTo(new CloudBridgeConfigurationSyncClient(scopeFactory, boxId, wrongCredential));

        var definition = await GetRequiredService<DefinitionSyncService>().RunOnceAsync();
        var configuration = await GetRequiredService<ConfigurationSyncService>().RunOnceAsync();
        await PullCommandsAsync(new CloudBridgeBranchCommandClient(scopeFactory, boxId, wrongCredential));
        var unknownBox = await GetRequiredService<IDefinitionSyncAppService>().GetDefinitionsAsync(
            DefinitionRequest(Guid.NewGuid(), wrongCredential, BoxVersion));

        definition.IsSuccess.ShouldBeFalse();
        definition.IsBoxOutdated.ShouldBeFalse();
        configuration.IsSuccess.ShouldBeFalse();
        configuration.IsBoxOutdated.ShouldBeFalse();
        _channelStatus.Get(BranchBoxChannel.Definitions).IsBoxOutdated.ShouldBeFalse();
        _channelStatus.Get(BranchBoxChannel.Configuration).IsBoxOutdated.ShouldBeFalse();
        _channelStatus.Get(BranchBoxChannel.StockCommands).IsBoxOutdated.ShouldBeFalse();
        unknownBox.Accepted.ShouldBeFalse();
        unknownBox.ProtocolVersion.ShouldBe(BoxVersion);
    }

    private void SetCloudRange(string channel, int current, int minSupported) =>
        GetRequiredService<IOptions<SyncProtocolOptions>>().Value.Channels[channel] =
            new SyncProtocolRange(current, minSupported);

    private static DefinitionSyncRequestDto DefinitionRequest(Guid boxId, string credential, int protocolVersion) => new()
    {
        BoxId = boxId,
        Credential = credential,
        ProtocolVersion = protocolVersion
    };

    private static ConfigurationSyncRequestDto ConfigurationRequest(Guid boxId, string credential, int protocolVersion) => new()
    {
        BoxId = boxId,
        Credential = credential,
        ProtocolVersion = protocolVersion
    };

    private static PullBranchCommandDto PullRequest(Guid boxId, string credential, int protocolVersion) => new()
    {
        BoxId = boxId,
        Credential = credential,
        ProtocolVersion = protocolVersion
    };

    private Task EnableAsync(string settingName) => WithUnitOfWorkAsync(() =>
        _settingManager.SetAsync(
            settingName, "true", ConfigurationSyncConsts.TenantProviderName, providerKey: null, forceToSet: true));

    private async Task<(Guid BoxId, string Credential)> ProvisionBoxAsync()
    {
        var result = (Guid.Empty, string.Empty);
        await WithUnitOfWorkAsync(async () =>
        {
            var box = await _boxManager.CreateAsync(SyncTestData.BranchId, "Protokol kutusu");
            var token = await _boxManager.IssueEnrollmentTokenAsync(box.Id);
            var (enrolled, credential) = await _boxManager.EnrollAsync(box.Id, token);
            await ActivateBoxForTestAsync(box.Id);
            result = (enrolled.Id, credential);
        });
        return result;
    }

    private async Task<Guid> QueueCommandAsync(Guid boxId)
    {
        // Bulutun saati yerel olabilir: teslim edilebilirlik kendi saatine göre bakar, bu yüzden
        // geçmişte hazır ve süresiz bir komut kurulur.
        var availableAt = DateTime.UtcNow.AddDays(-1);
        var command = new BranchCommand(
            Guid.NewGuid(), SyncTestData.BranchId, boxId, 1,
            InventoryBranchCommandNames.CreateStockCount, BranchCommandConsts.ProtocolVersion,
            "{}", "HASH", "idem-protokol", Guid.NewGuid(), Guid.NewGuid(), null, null, availableAt, null);

        await WithUnitOfWorkAsync(async () =>
            await GetRequiredService<IRepository<BranchCommand, Guid>>().InsertAsync(command, autoSave: true));

        return command.Id;
    }
}
