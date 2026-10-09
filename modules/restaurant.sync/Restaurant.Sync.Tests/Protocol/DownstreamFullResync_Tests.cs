using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Restaurant.Devices.Services;
using Restaurant.Inventory.Entities;
using Restaurant.Products.Entities;
using Restaurant.Sync.Bootstrap;
using Restaurant.Sync.Bootstrap.Payloads;
using Restaurant.Sync.Configuration;
using Restaurant.Sync.Definition;
using Restaurant.Sync.Dtos;
using Restaurant.Sync.Entities;
using Restaurant.Sync.Runtime;
using Restaurant.Sync.Services;
using Restaurant.Sync.Tests.Bootstrap;
using Restaurant.Sync.Tests.ConfigurationSync;
using Restaurant.Sync.Tests.DefinitionSync;
using Shouldly;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;
using Volo.Abp.Domain.Repositories;
using Volo.Abp.Identity;
using Volo.Abp.SettingManagement;
using Xunit;

namespace Restaurant.Sync.Tests.Protocol;

/// <summary>
/// Kutunun yazılım sürümü değişince her aşağı kanalın ilk turu tam eşitlemedir: "bilinen imleç/özet
/// yok" gider ve bulut tam veriyi gönderir. Sürüm aynıysa (yeniden başlatma dâhil) tam eşitleme olmaz.
/// </summary>
public class DownstreamFullResync_Tests : SyncIntegrationTestBase
{
    private static readonly Guid Generation = Guid.NewGuid();

    private readonly FakeBranchBoxIdentityStore _identityStore;
    private readonly FakeCatalogSyncClient _catalogClient;
    private readonly FakeIdentitySyncClient _identityClient;
    private readonly FakeConfigurationSyncClient _configurationClient;
    private readonly FakeDefinitionSyncClient _definitionClient;
    private readonly FakeBranchBoxSoftwareVersionProvider _version;

    public DownstreamFullResync_Tests()
    {
        _identityStore = GetRequiredService<FakeBranchBoxIdentityStore>();
        _catalogClient = GetRequiredService<FakeCatalogSyncClient>();
        _identityClient = GetRequiredService<FakeIdentitySyncClient>();
        _configurationClient = GetRequiredService<FakeConfigurationSyncClient>();
        _definitionClient = GetRequiredService<FakeDefinitionSyncClient>();
        _version = GetRequiredService<FakeBranchBoxSoftwareVersionProvider>();

        _identityStore.Reset();
        _catalogClient.Reset();
        _identityClient.Reset();
        _configurationClient.Reset();
        _definitionClient.Reset();
        _identityStore.Provision(Guid.NewGuid(), SyncTestData.BranchId, activationPending: false);
        _version.Version = "test-1.0";
    }

    [Fact]
    public async Task Surum_degisince_ilk_tur_tam_esitlemedir()
    {
        await RunAllChannelsAsync(GetServices(), sequence: 5, step: 0);

        // Aynı sürüm: kutu elindeki imleç ve özetle sorar.
        await RunAllChannelsAsync(GetServices(), sequence: 5, step: 1);
        AssertIncremental();

        // Kutu güncellendi: dört kanalın ilk turu "bilinen imleç/özet yok" ile gider.
        _version.Version = "test-2.0";
        var services = GetServices();
        await RunAllChannelsAsync(services, sequence: 6, step: 2);
        _catalogClient.LastSince.ShouldBeNull();
        _catalogClient.LastFeedGeneration.ShouldBeNull();
        _catalogClient.LastAfterSequence.ShouldBeNull();
        _identityClient.LastSince.ShouldBeNull();
        _identityClient.LastFeedGeneration.ShouldBeNull();
        _identityClient.LastAfterSequence.ShouldBeNull();
        _configurationClient.LastKnownHash.ShouldBeNull();
        _definitionClient.LastKnownHash.ShouldBeNull();

        // Tam eşitleme bitti: sürüm kaydedildi ve sonraki tur yeniden artımlı.
        await RunAllChannelsAsync(services, sequence: 6, step: 3);
        AssertIncremental();
        await AssertRecordedVersionAsync("test-2.0");
    }

    [Fact]
    public async Task Ayni_surumle_yeniden_baslamada_tam_esitleme_yapilmaz()
    {
        await RunAllChannelsAsync(GetServices(), sequence: 5, step: 0);

        // Yeniden başlatma: bellekteki durum gider, yeni örnekler aynı veritabanını okur.
        var restarted = GetServices();
        await RunAllChannelsAsync(restarted, sequence: 5, step: 1);

        AssertIncremental();
    }

    [Fact]
    public async Task Sayfali_tam_esitleme_son_sayfada_surumu_yazar()
    {
        GetRequiredService<IOptions<CatalogSyncOptions>>().Value.MaxPagesPerRun = 1;
        var t0 = DateTime.UtcNow.AddMinutes(-10);
        _catalogClient.EnqueuePage(LegacyPage(t0, hasMore: false));
        (await GetRequiredService<CatalogSyncService>().RunOnceAsync()).IsSuccess.ShouldBeTrue();

        _version.Version = "test-2.0";
        var service = GetRequiredService<CatalogSyncService>();
        var firstPageVersion = t0.AddMinutes(1);
        _catalogClient.EnqueuePage(LegacyPage(firstPageVersion, hasMore: true));
        _catalogClient.EnqueuePage(LegacyPage(firstPageVersion.AddMinutes(1), hasMore: false));

        var first = await service.RunOnceAsync();

        first.HasMore.ShouldBeTrue();
        _catalogClient.LastSince.ShouldBeNull();
        (await ReadCatalogStateAsync()).LastSyncedSoftwareVersion.ShouldBe("test-1.0");

        // Tur sayfa sınırında kesildi: sonraki tur baştan başlamaz, durumdaki imleçle sürer.
        var second = await service.RunOnceAsync();

        second.IsSuccess.ShouldBeTrue();
        _catalogClient.LastSince.ShouldBe(firstPageVersion);
        (await ReadCatalogStateAsync()).LastSyncedSoftwareVersion.ShouldBe("test-2.0");
    }

    [Fact]
    public async Task Tam_esitleme_ortada_kesilir_ve_surec_yeniden_baslarsa_bastan_yapilir()
    {
        GetRequiredService<IOptions<CatalogSyncOptions>>().Value.MaxPagesPerRun = 1;
        var t0 = DateTime.UtcNow.AddMinutes(-10);
        _catalogClient.EnqueuePage(LegacyPage(t0, hasMore: false));
        (await GetRequiredService<CatalogSyncService>().RunOnceAsync()).IsSuccess.ShouldBeTrue();

        _version.Version = "test-2.0";
        _catalogClient.EnqueuePage(LegacyPage(t0.AddMinutes(1), hasMore: true));
        (await GetRequiredService<CatalogSyncService>().RunOnceAsync()).HasMore.ShouldBeTrue();

        // Süreç yeniden başladı: sürüm hâlâ kaydedilmediği için tam eşitleme yeniden başlar.
        _catalogClient.EnqueuePage(LegacyPage(t0.AddMinutes(2), hasMore: false));
        var restarted = ActivatorUtilities.CreateInstance<CatalogSyncService>(ServiceProvider);
        (await restarted.RunOnceAsync()).IsSuccess.ShouldBeTrue();

        _catalogClient.LastSince.ShouldBeNull();
        (await ReadCatalogStateAsync()).LastSyncedSoftwareVersion.ShouldBe("test-2.0");
    }

    /// <summary>
    /// Sürüm değişince tanım ve yapılandırma kanalı, bulutun içeriği kutunun uyguladığı özetle aynı olsa da
    /// tam içeriği yeniden uygular: kutudaki veri önceki sürümün eksik yazdığı hâliyle kalmaz.
    /// </summary>
    [Fact]
    public async Task Surum_degisince_tanim_ve_yapilandirma_ayni_ozetteki_tam_icerigi_uygular()
    {
        const string managedSetting = "Inventory.AllowNegativeStock";
        var definition = new IngredientDefinition(
            Guid.NewGuid(), "Tam eşitleme tanımı", "REST349-TAM", UnitOfMeasure.Kilogram);
        await WithUnitOfWorkAsync(async () =>
            await GetRequiredService<IRepository<IngredientDefinition, Guid>>().InsertAsync(definition, autoSave: true));
        var definitionBytes = DefinitionSnapshotSerializer.Serialize(await ExportDefinitionsAsync());
        var configuration = FakeConfigurationSyncClient.Snapshot(
            new DateTime(2026, 10, 1, 12, 0, 0, DateTimeKind.Utc),
            settings: new List<ConfigurationSettingDto> { new() { Name = managedSetting, Value = "true" } });

        _definitionClient.Enqueue(DefinitionBatch(definitionBytes));
        _configurationClient.Enqueue(configuration);
        (await GetRequiredService<DefinitionSyncService>().RunOnceAsync()).IsSuccess.ShouldBeTrue();
        (await GetRequiredService<ConfigurationSyncService>().RunOnceAsync()).IsSuccess.ShouldBeTrue();

        // Kutudaki veri buluttakinden ayrıldı, ama uygulanan özet aynı kaldı.
        var settings = GetRequiredService<ISettingManager>();
        await WithUnitOfWorkAsync(async () =>
        {
            var repository = GetRequiredService<IRepository<IngredientDefinition, Guid>>();
            var stored = await repository.GetAsync(definition.Id);
            stored.SetName("Eski sürümün yazdığı ad");
            await repository.UpdateAsync(stored, autoSave: true);
            await settings.SetAsync(managedSetting, "false",
                ConfigurationSyncConsts.TenantProviderName, providerKey: null, forceToSet: true);
        });

        _version.Version = "test-2.0";
        _definitionClient.Enqueue(DefinitionBatch(definitionBytes));
        _configurationClient.Enqueue(configuration);
        var definitionResult = await ActivatorUtilities.CreateInstance<DefinitionSyncService>(ServiceProvider).RunOnceAsync();
        var configurationResult = await ActivatorUtilities.CreateInstance<ConfigurationSyncService>(ServiceProvider).RunOnceAsync();

        definitionResult.IsSuccess.ShouldBeTrue(definitionResult.Error);
        configurationResult.IsSuccess.ShouldBeTrue(configurationResult.Error);
        await WithUnitOfWorkAsync(async () =>
        {
            (await GetRequiredService<IRepository<IngredientDefinition, Guid>>().GetAsync(definition.Id))
                .Name.ShouldBe("Tam eşitleme tanımı");
            (await settings.GetOrNullAsync(managedSetting, ConfigurationSyncConsts.TenantProviderName, null))
                .ShouldBe("true");
        });
    }

    /// <summary>
    /// Akış açıkken kutu güncel olsa da (aynı nesil, ilerlemeyen sıra) sürüm değişince gelen tam veri
    /// uygulanır: elindeki veri önceki sürümün atladığı kayıtları içermiyor olabilir.
    /// </summary>
    [Fact]
    public async Task Akis_acikken_surum_degisince_tam_veri_ilerlemeyen_sirada_da_uygulanir()
    {
        var (boxId, credential) = await ProvisionBoxAsync();
        await EnableChangeFeedsAsync();
        await WithUnitOfWorkAsync(async () => await GetRequiredService<IRepository<Department, Guid>>()
            .InsertAsync(new Department(Guid.NewGuid(), SyncTestData.BranchId, "Tam eşitleme bölümü"), autoSave: true));
        await WithUnitOfWorkAsync(async () =>
        {
            await GetRequiredService<OrganizationUnitManager>().CreateAsync(
                new OrganizationUnit(SyncTestData.BranchId, "Tam eşitleme şubesi"));
            var userId = Guid.NewGuid();
            var user = new IdentityUser(userId, $"tam-esitleme-{userId:N}", $"tam-esitleme-{userId:N}@test.local");
            user.AddOrganizationUnit(SyncTestData.BranchId);
            await GetRequiredService<IRepository<IdentityUser, Guid>>().InsertAsync(user, autoSave: true);
        });
        var scopeFactory = GetRequiredService<IServiceScopeFactory>();
        _catalogClient.ForwardTo(new CloudBridgeCatalogSyncClient(scopeFactory, boxId, credential));
        _identityClient.ForwardTo(new CloudBridgeIdentitySyncClient(scopeFactory, boxId, credential));

        var services = GetServices();
        var initialCatalog = await services.Catalog.RunOnceAsync();
        var initialIdentity = await services.Identity.RunOnceAsync();
        initialCatalog.IsSuccess.ShouldBeTrue(initialCatalog.Error);
        initialIdentity.IsSuccess.ShouldBeTrue(initialIdentity.Error);
        initialCatalog.AppliedRecordCount.ShouldBeGreaterThan(0);
        initialIdentity.AppliedRecordCount.ShouldBeGreaterThan(0);
        var catalogState = await ReadCatalogStateAsync();

        _version.Version = "test-2.0";
        services = GetServices();
        var catalog = await services.Catalog.RunOnceAsync();
        var identity = await services.Identity.RunOnceAsync();

        _catalogClient.LastAfterSequence.ShouldBeNull();
        _identityClient.LastAfterSequence.ShouldBeNull();
        (await ReadCatalogStateAsync()).LastAppliedSequence.ShouldBe(catalogState.LastAppliedSequence);
        catalog.AppliedRecordCount.ShouldBe(initialCatalog.AppliedRecordCount);
        identity.AppliedRecordCount.ShouldBe(initialIdentity.AppliedRecordCount);
        await WithUnitOfWorkAsync(async () =>
        {
            (await Single<CatalogSyncState>()).LastSyncedSoftwareVersion.ShouldBe("test-2.0");
            (await Single<IdentitySyncState>()).LastSyncedSoftwareVersion.ShouldBe("test-2.0");
        });
    }

    /// <summary>
    /// Kutu imleci boş gittiğinde bulutun tam veri döndüğü: değişiklik akışı açıkken de kapalıyken de
    /// katalog ve kimlik kanalı "tam" yanıt verir.
    /// </summary>
    [Fact]
    public async Task Bos_imlecle_gelen_katalog_ve_kimlik_istegine_bulut_tam_veri_dondurur()
    {
        var (boxId, credential) = await ProvisionBoxAsync();
        await EnableChangeFeedsAsync();

        var catalog = await GetRequiredService<ICatalogSyncAppService>().GetCatalogAsync(
            new CatalogSyncRequestDto { BoxId = boxId, Credential = credential });
        var identity = await GetRequiredService<IIdentitySyncAppService>().GetIdentityAsync(
            new IdentitySyncRequestDto { BoxId = boxId, Credential = credential });

        catalog.Accepted.ShouldBeTrue();
        catalog.UsesChangeFeed.ShouldBeTrue();
        catalog.IsFullSnapshot.ShouldBeTrue();
        identity.Accepted.ShouldBeTrue();
        identity.UsesChangeFeed.ShouldBeTrue();
        identity.IsFullSnapshot.ShouldBeTrue();
    }

    private sealed record Services(
        CatalogSyncService Catalog,
        IdentitySyncService Identity,
        ConfigurationSyncService Configuration,
        DefinitionSyncService Definition);

    private Services GetServices() => new(
        ActivatorUtilities.CreateInstance<CatalogSyncService>(ServiceProvider),
        ActivatorUtilities.CreateInstance<IdentitySyncService>(ServiceProvider),
        ActivatorUtilities.CreateInstance<ConfigurationSyncService>(ServiceProvider),
        ActivatorUtilities.CreateInstance<DefinitionSyncService>(ServiceProvider));

    /// <summary>
    /// Dört kanalın bir turu. <paramref name="step"/> 0 ve 2'de bulut yeni içerik (tam yanıt), 1 ve 3'te
    /// "değişmedi" yanıtı verir; <paramref name="sequence"/> değişiklik akışının geldiği sıradır.
    /// </summary>
    private async Task RunAllChannelsAsync(Services services, long sequence, int step)
    {
        var full = step is 0 or 2;
        var version = new DateTime(2026, 10, 1, 12, 0, 0, DateTimeKind.Utc).AddMinutes(step);

        _catalogClient.EnqueuePage(new CatalogSnapshotDto
        {
            Accepted = true,
            IsFullSnapshot = full,
            Version = version,
            ServerTime = version,
            UsesChangeFeed = true,
            FeedGeneration = Generation,
            FromSequence = full ? null : sequence,
            ToSequence = sequence
        });
        _identityClient.EnqueuePage(new IdentitySnapshotDto
        {
            Accepted = true,
            IsFullSnapshot = full,
            Version = version,
            ServerTime = version,
            UsesChangeFeed = true,
            FeedGeneration = Generation,
            FromSequence = full ? null : sequence,
            ToSequence = sequence
        });

        var configuration = FakeConfigurationSyncClient.Snapshot(version);
        if (!full)
        {
            configuration.IsUnchanged = true;
        }

        _configurationClient.Enqueue(configuration);

        var bytes = DefinitionSnapshotSerializer.Serialize(EmptyDefinitionContent());
        _definitionClient.Enqueue(new DefinitionSyncBatchDto
        {
            Accepted = true,
            IsEnabled = true,
            IsUnchanged = !full,
            Version = version,
            ServerTime = version,
            Hash = DefinitionSnapshotSerializer.ComputeHash(bytes),
            BatchCount = 1,
            Content = full ? bytes : Array.Empty<byte>()
        });

        (await services.Catalog.RunOnceAsync()).IsSuccess.ShouldBeTrue();
        (await services.Identity.RunOnceAsync()).IsSuccess.ShouldBeTrue();
        (await services.Configuration.RunOnceAsync()).IsSuccess.ShouldBeTrue();
        var definition = await services.Definition.RunOnceAsync();
        definition.IsSuccess.ShouldBeTrue(definition.Error);
    }

    private void AssertIncremental()
    {
        _catalogClient.LastFeedGeneration.ShouldBe(Generation);
        _catalogClient.LastAfterSequence.ShouldNotBeNull();
        _identityClient.LastFeedGeneration.ShouldBe(Generation);
        _identityClient.LastAfterSequence.ShouldNotBeNull();
        _configurationClient.LastKnownHash.ShouldNotBeNullOrEmpty();
        _definitionClient.LastKnownHash.ShouldNotBeNullOrEmpty();
    }

    private async Task AssertRecordedVersionAsync(string expected)
    {
        await WithUnitOfWorkAsync(async () =>
        {
            (await Single<CatalogSyncState>()).LastSyncedSoftwareVersion.ShouldBe(expected);
            (await Single<IdentitySyncState>()).LastSyncedSoftwareVersion.ShouldBe(expected);
            (await Single<ConfigurationSyncState>()).LastSyncedSoftwareVersion.ShouldBe(expected);
            (await Single<DefinitionSyncState>()).LastSyncedSoftwareVersion.ShouldBe(expected);
        });
    }

    private async Task<TState> Single<TState>() where TState : class, Volo.Abp.Domain.Entities.IEntity<Guid>, Restaurant.Shared.Organizations.IMultiOrganizationUnit =>
        (await GetRequiredService<IRepository<TState, Guid>>().GetQueryableAsync())
        .Single(x => x.OrganizationUnitId == SyncTestData.BranchId);

    private async Task<CatalogSyncState> ReadCatalogStateAsync()
    {
        CatalogSyncState state = null!;
        await WithUnitOfWorkAsync(async () => state = await Single<CatalogSyncState>());
        return state;
    }

    private static CatalogSnapshotDto LegacyPage(DateTime version, bool hasMore) => new()
    {
        Accepted = true,
        IsFullSnapshot = true,
        HasMore = hasMore,
        Version = version,
        ServerTime = version
    };

    private static DefinitionSnapshotContentDto EmptyDefinitionContent()
    {
        var empty = JsonSerializer.SerializeToUtf8Bytes(new BootstrapSectionContent(), BootstrapJson.Options);

        return new DefinitionSnapshotContentDto
        {
            Sections =
            {
                new DefinitionSnapshotSectionDto
                {
                    Name = DefinitionSyncConsts.IngredientsSection, RecordCount = 0, Content = empty
                },
                new DefinitionSnapshotSectionDto
                {
                    Name = DefinitionSyncConsts.RecipesSection, RecordCount = 0, Content = empty
                }
            }
        };
    }

    private static DefinitionSyncBatchDto DefinitionBatch(byte[] bytes) => new()
    {
        Accepted = true,
        IsEnabled = true,
        Version = DateTime.UtcNow,
        ServerTime = DateTime.UtcNow,
        Hash = DefinitionSnapshotSerializer.ComputeHash(bytes),
        BatchCount = 1,
        Content = bytes
    };

    private async Task<DefinitionSnapshotContentDto> ExportDefinitionsAsync()
    {
        var content = new DefinitionSnapshotContentDto();
        var channelSections = GetRequiredService<DefinitionChannelSections>();
        var definitions = GetRequiredService<BootstrapExportDefinitions>();

        await WithUnitOfWorkAsync(async () =>
        {
            var context = new BootstrapExportContext(
                Guid.NewGuid(), Guid.NewGuid(), null, SyncTestData.BranchId, DateTime.UtcNow, null);

            foreach (var name in new[] { DefinitionSyncConsts.IngredientsSection, DefinitionSyncConsts.RecipesSection })
            {
                var section = await (channelSections.Find(name) ?? definitions.Find(name))!.ExportAsync(context);
                content.Sections.Add(new DefinitionSnapshotSectionDto
                {
                    Name = name,
                    RecordCount = section.RecordCount,
                    Content = section.Content
                });
            }
        });

        return content;
    }

    private async Task EnableChangeFeedsAsync()
    {
        var settings = GetRequiredService<ISettingManager>();
        await WithUnitOfWorkAsync(async () =>
        {
            await settings.SetAsync(SyncSettings.CatalogChangeFeedEnabled, "true",
                ConfigurationSyncConsts.TenantProviderName, providerKey: null, forceToSet: true);
            await settings.SetAsync(SyncSettings.IdentityChangeFeedEnabled, "true",
                ConfigurationSyncConsts.TenantProviderName, providerKey: null, forceToSet: true);
        });
    }

    private async Task<(Guid BoxId, string Credential)> ProvisionBoxAsync()
    {
        var boxManager = GetRequiredService<BranchBoxManager>();
        var result = (Guid.Empty, string.Empty);
        await WithUnitOfWorkAsync(async () =>
        {
            var box = await boxManager.CreateAsync(SyncTestData.BranchId, "Tam eşitleme kutusu");
            var token = await boxManager.IssueEnrollmentTokenAsync(box.Id);
            var (enrolled, credential) = await boxManager.EnrollAsync(box.Id, token);
            result = (enrolled.Id, credential);
        });
        return result;
    }
}
