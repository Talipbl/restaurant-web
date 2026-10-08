using Microsoft.Extensions.DependencyInjection;
using Restaurant.Devices.ChannelHealth;
using Restaurant.Inventory;
using Restaurant.Inventory.Entities;
using Restaurant.Products.Entities;
using Restaurant.Products.Enums;
using Restaurant.Shared.Data;
using Restaurant.Sync.Bootstrap;
using Restaurant.Sync.Bootstrap.Payloads;
using Restaurant.Sync.ChangeFeed;
using Restaurant.Sync.Definition;
using Restaurant.Sync.Dtos;
using Restaurant.Sync.Entities;
using Restaurant.Sync.Runtime;
using Restaurant.Sync.Tests.Bootstrap;
using Restaurant.Sync.Tests.DefinitionSync;
using Shouldly;
using System;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Threading.Tasks;
using Volo.Abp.Domain.Repositories;
using Xunit;

namespace Restaurant.Sync.Tests.Protocol;

/// <summary>
/// Eski kutunun daha yeni bir buluttan aldığı, kendisinin tanımadığı veri: bilinmeyen alan,
/// bilinmeyen değişiklik türü, tanımsız enum değeri.
/// </summary>
public class DownstreamUnknownData_Tests : SyncIntegrationTestBase
{
    private static readonly Guid BranchId = Guid.Parse("22222222-2222-2222-2222-222222222222");

    private readonly FakeBranchBoxIdentityStore _identityStore;
    private readonly FakeCatalogSyncClient _catalogClient;
    private readonly FakeDefinitionSyncClient _definitionClient;

    public DownstreamUnknownData_Tests()
    {
        _identityStore = GetRequiredService<FakeBranchBoxIdentityStore>();
        _catalogClient = GetRequiredService<FakeCatalogSyncClient>();
        _definitionClient = GetRequiredService<FakeDefinitionSyncClient>();

        _identityStore.Reset();
        _catalogClient.Reset();
        _definitionClient.Reset();
        _identityStore.Provision(Guid.NewGuid(), SyncTestData.BranchId, activationPending: false);
    }

    [Fact]
    public async Task Bilinmeyen_alanli_katalog_kaydi_uygulanir()
    {
        var snapshot = SnapshotWithProduct(out var productId, out var variantId);

        // Daha yeni bulut, kutunun DTO'sunda olmayan alanlar gönderir; kutu JSON'u HTTP istemcisinin
        // kullandığı Web ayarlarıyla okur.
        var node = JsonSerializer.SerializeToNode(snapshot, JsonSerializerOptions.Web)!;
        node["products"]![0]!["gelecekteBirAlan"] = "x";
        node["products"]![0]!["variants"]![0]!["baskaAlan"] = 5;
        var received = node.Deserialize<CatalogSnapshotDto>(JsonSerializerOptions.Web)!;

        await ApplyCatalogAsync(received);

        await WithUnitOfWorkAsync(async () =>
        {
            var product = await GetRequiredService<IRepository<Product, Guid>>().GetAsync(productId);
            product.Name.ShouldBe("Bilinmeyen alanlı ürün");
            var variant = await GetRequiredService<IRepository<ProductVariant, Guid>>().GetAsync(variantId);
            variant.Price.ShouldBe(42m);
        });
    }

    [Fact]
    public async Task Degisiklik_akisinda_taninmayan_tur_turu_durdurmaz_ve_imlec_ilerler()
    {
        var generation = Guid.NewGuid();
        var page = SnapshotWithProduct(out _, out _);
        page.UsesChangeFeed = true;
        page.FeedGeneration = generation;
        page.FromSequence = 1;
        page.ToSequence = 2;
        page.Changes.Add(Change(1, "hologram-ekran"));
        page.Changes.Add(Change(2, SyncChangeFeedProjectionKinds.Product));
        _catalogClient.EnqueuePage(page);

        var result = await GetRequiredService<CatalogSyncService>().RunOnceAsync();

        result.IsSuccess.ShouldBeTrue(result.Error);
        await WithUnitOfWorkAsync(async () =>
        {
            var state = (await GetRequiredService<IRepository<CatalogSyncState, Guid>>().GetQueryableAsync())
                .Single(x => x.OrganizationUnitId == SyncTestData.BranchId);
            state.LastAppliedSequence.ShouldBe(2);
            state.FeedGeneration.ShouldBe(generation);
        });
    }

    [Fact]
    public async Task Degisiklik_akisinda_taninmayan_tur_kimlik_kanalinda_da_turu_durdurmaz()
    {
        var generation = Guid.NewGuid();
        var page = new IdentitySnapshotDto
        {
            Accepted = true,
            IsFullSnapshot = true,
            Version = DateTime.UtcNow,
            ServerTime = DateTime.UtcNow,
            UsesChangeFeed = true,
            FeedGeneration = generation,
            FromSequence = 1,
            ToSequence = 2,
            Changes = { Change(1, "hologram-ekran"), Change(2, SyncChangeFeedProjectionKinds.User) }
        };
        GetRequiredService<FakeIdentitySyncClient>().EnqueuePage(page);

        var result = await GetRequiredService<IdentitySyncService>().RunOnceAsync();

        result.IsSuccess.ShouldBeTrue(result.Error);
        await WithUnitOfWorkAsync(async () =>
        {
            var state = (await GetRequiredService<IRepository<IdentitySyncState, Guid>>().GetQueryableAsync())
                .Single(x => x.OrganizationUnitId == SyncTestData.BranchId);
            state.LastAppliedSequence.ShouldBe(2);
        });
    }

    [Fact]
    public async Task Taninmayan_tur_sayisi_kanal_raporuna_yansir()
    {
        var catalogPage = SnapshotWithProduct(out _, out _);
        catalogPage.UsesChangeFeed = true;
        catalogPage.FeedGeneration = Guid.NewGuid();
        catalogPage.FromSequence = 1;
        catalogPage.ToSequence = 3;
        catalogPage.Changes.Add(Change(1, "hologram-ekran"));
        catalogPage.Changes.Add(Change(2, "baska-yeni-tur"));
        catalogPage.Changes.Add(Change(3, SyncChangeFeedProjectionKinds.Product));
        _catalogClient.EnqueuePage(catalogPage);
        GetRequiredService<FakeIdentitySyncClient>().EnqueuePage(new IdentitySnapshotDto
        {
            Accepted = true,
            IsFullSnapshot = true,
            Version = DateTime.UtcNow,
            ServerTime = DateTime.UtcNow,
            UsesChangeFeed = true,
            FeedGeneration = Guid.NewGuid(),
            FromSequence = 1,
            ToSequence = 1,
            Changes = { Change(1, "hologram-ekran") }
        });

        (await GetRequiredService<CatalogSyncService>().RunOnceAsync()).IsSuccess.ShouldBeTrue();
        (await GetRequiredService<IdentitySyncService>().RunOnceAsync()).IsSuccess.ShouldBeTrue();

        // Sayı rapora BranchBox host'unda taşınır (BranchBoxHeartbeatChannels_Tests); burada kaynağı sınanır.
        var status = GetRequiredService<DownstreamChannelStatus>();
        status.Get(BranchBoxChannel.Catalog).SkippedRecordCount.ShouldBe(2);
        status.Get(BranchBoxChannel.Identity).SkippedRecordCount.ShouldBe(1);
    }

    [Fact]
    public async Task Tanimsiz_enum_degeri_katalog_kaydinda_korunarak_yazilir_ve_sayilir()
    {
        var snapshot = SnapshotWithProduct(out _, out var variantId);
        snapshot.Products.Add(new CatalogProductDto
        {
            Id = Guid.NewGuid(),
            Name = "Enum'suz ürün",
            Code = "URN-ENUMSUZ",
            CategoryId = snapshot.Categories[0].Id,
            IsActive = true,
            Variants =
            {
                new CatalogProductVariantDto
                {
                    Id = Guid.NewGuid(),
                    Code = "VAR-ENUMSUZ",
                    Price = 5m,
                    Currency = "TRY",
                    Unit = "Adet",
                    IsActive = true,
                    IsDefault = true,
                    IsAvailableForSale = true
                }
            }
        });
        snapshot.Products[0].Variants[0].StockMode = (ProductStockMode)99;

        await ApplyCatalogAsync(snapshot);

        await WithUnitOfWorkAsync(async () =>
            ((int)(await GetRequiredService<IRepository<ProductVariant, Guid>>().GetAsync(variantId)).StockMode)
                .ShouldBe(99));
        // Yalnız tanımsız değer taşıyan ürün sayılır.
        GetRequiredService<DownstreamChannelStatus>()
            .Get(BranchBoxChannel.Catalog).UnknownEnumRecordCount.ShouldBe(1);
    }

    [Fact]
    public async Task Tanimsiz_sayisal_enum_degeri_katalog_kaydindan_oldugu_gibi_yazilir()
    {
        var snapshot = SnapshotWithProduct(out _, out var variantId);
        var node = JsonSerializer.SerializeToNode(snapshot, JsonSerializerOptions.Web)!;
        node["products"]![0]!["variants"]![0]!["stockMode"] = 99;
        var received = node.Deserialize<CatalogSnapshotDto>(JsonSerializerOptions.Web)!;

        await ApplyCatalogAsync(received);

        await WithUnitOfWorkAsync(async () =>
        {
            var variant = await GetRequiredService<IRepository<ProductVariant, Guid>>().GetAsync(variantId);
            ((int)variant.StockMode).ShouldBe(99);
        });
    }

    [Fact]
    public async Task Tanimsiz_sayisal_enum_degeri_tanim_satirindan_oldugu_gibi_yazilir()
    {
        var definition = new IngredientDefinition(
            Guid.NewGuid(), "Enum sınaması", "REST349-ENUM", UnitOfMeasure.Kilogram);
        await WithUnitOfWorkAsync(async () =>
            await GetRequiredService<IRepository<IngredientDefinition, Guid>>()
                .InsertAsync(definition, autoSave: true));

        // Alerjen alanı [Flags]: kutunun bilmediği bir bit, daha yeni bulutun eklediği bir alerjen olabilir.
        const long unknownBit = 1L << 50;
        var content = await ExportAsync(ingredients =>
            SetAllergenTags(ingredients, definition.Id, unknownBit));

        var result = await ApplyDefinitionsAsync(content);

        result.IsSuccess.ShouldBeTrue(result.Error);
        await WithUnitOfWorkAsync(async () =>
        {
            var stored = await GetRequiredService<IRepository<IngredientDefinition, Guid>>().GetAsync(definition.Id);
            ((long)stored.AllergenTags).ShouldBe(unknownBit);
        });
    }

    [Fact]
    public async Task Tanimsiz_enum_degeri_korunarak_yazilir_ve_sayilir()
    {
        var known = new IngredientDefinition(Guid.NewGuid(), "Bilinen", "REST349-BILINEN", UnitOfMeasure.Kilogram);
        var unknown = new IngredientDefinition(Guid.NewGuid(), "Tanımsız", "REST349-TANIMSIZ", UnitOfMeasure.Kilogram);
        // Temel birim paylaşılan statik bir örnektir; iki tanım aynı iş biriminde izlenemez.
        await WithUnitOfWorkAsync(async () =>
            await GetRequiredService<IRepository<IngredientDefinition, Guid>>().InsertAsync(known, autoSave: true));
        await WithUnitOfWorkAsync(async () =>
            await GetRequiredService<IRepository<IngredientDefinition, Guid>>().InsertAsync(unknown, autoSave: true));

        var content = await ExportAsync(ingredients =>
            SetAllergenTags(ingredients, unknown.Id, (long)AllergenType.Gluten | (1L << 50)));

        (await ApplyDefinitionsAsync(content)).IsSuccess.ShouldBeTrue();

        // Tanımlı bitlerin birleşimi tanımlıdır: yalnız bilinmeyen bitli kayıt sayılır.
        GetRequiredService<DownstreamChannelStatus>()
            .Get(BranchBoxChannel.Definitions).UnknownEnumRecordCount.ShouldBe(1);
    }

    [Fact]
    public void Flags_enum_icin_tanimli_bitlerin_birlesimi_taninmayan_sayilmaz()
    {
        UnknownEnumCounter.IsDefined(typeof(AllergenType), AllergenType.Gluten | AllergenType.Peanuts).ShouldBeTrue();
        UnknownEnumCounter.IsDefined(typeof(AllergenType), (AllergenType)(1L << 50)).ShouldBeFalse();
        UnknownEnumCounter.IsDefined(typeof(ProductStockMode), (ProductStockMode)99).ShouldBeFalse();
        UnknownEnumCounter.IsDefined(typeof(ProductStockMode), ProductStockMode.DirectStockLink).ShouldBeTrue();
    }

    [Fact]
    public async Task Tanim_bolumunde_bilinmeyen_kayit_turu_turu_durdurmaz()
    {
        var definition = new IngredientDefinition(
            Guid.NewGuid(), "Tur sınaması", "REST349-TUR", UnitOfMeasure.Kilogram);
        await WithUnitOfWorkAsync(async () =>
            await GetRequiredService<IRepository<IngredientDefinition, Guid>>()
                .InsertAsync(definition, autoSave: true));
        var content = await ExportAsync(ingredients => AddUnknownType(ingredients, rowCount: 2));

        var result = await ApplyDefinitionsAsync(content);

        result.IsSuccess.ShouldBeTrue(result.Error);
        await WithUnitOfWorkAsync(async () =>
            (await GetRequiredService<IRepository<IngredientDefinition, Guid>>().FindAsync(definition.Id))
                .ShouldNotBeNull());
    }

    [Fact]
    public async Task Bilinmeyen_kayit_turu_atlanan_sayiya_yansir()
    {
        var content = await ExportAsync(ingredients => AddUnknownType(ingredients, rowCount: 3));

        (await ApplyDefinitionsAsync(content)).IsSuccess.ShouldBeTrue();

        GetRequiredService<DownstreamChannelStatus>()
            .Get(BranchBoxChannel.Definitions).SkippedRecordCount.ShouldBe(3);
    }

    [Fact]
    public async Task Bilinen_turde_uygulanamayan_kayit_sayi_kontrolunu_dusurur()
    {
        // Bulut bir kayıt fazla saydı ve kutu bilinen türde bu kaydı bulamadı: tur hata verir.
        var content = await ExportAsync(ingredients => ingredients.RecordCount++);

        var result = await ApplyDefinitionsAsync(content);

        result.IsSuccess.ShouldBeFalse();
        await WithUnitOfWorkAsync(async () =>
        {
            var query = await GetRequiredService<IRepository<DefinitionSyncState, Guid>>().GetQueryableAsync();
            var state = query.Single(x => x.OrganizationUnitId == SyncTestData.BranchId);
            state.AppliedHash.ShouldBeNull();
            state.ConsecutiveFailureCount.ShouldBe(1);
        });
    }

    private async Task<DefinitionSyncResult> ApplyDefinitionsAsync(DefinitionSnapshotContentDto content)
    {
        var bytes = DefinitionSnapshotSerializer.Serialize(content);
        _definitionClient.Enqueue(new DefinitionSyncBatchDto
        {
            Accepted = true,
            IsEnabled = true,
            Version = DateTime.UtcNow,
            ServerTime = DateTime.UtcNow,
            Hash = DefinitionSnapshotSerializer.ComputeHash(bytes),
            BatchCount = 1,
            Content = bytes
        });

        return await GetRequiredService<DefinitionSyncService>().RunOnceAsync();
    }

    private static void SetAllergenTags(DefinitionSnapshotSectionDto ingredients, Guid definitionId, long allergenTags)
    {
        var parsed = JsonSerializer.Deserialize<BootstrapSectionContent>(ingredients.Content, BootstrapJson.Options)!;
        var row = parsed.Entities[typeof(IngredientDefinition).FullName!]
            .Single(x => x.Values["Id"].GetGuid() == definitionId);
        row.Values[nameof(IngredientDefinition.AllergenTags)] = JsonSerializer.SerializeToElement(allergenTags);
        ingredients.Content = JsonSerializer.SerializeToUtf8Bytes(parsed, BootstrapJson.Options);
    }

    /// <summary>Daha yeni bulutun eklediği, kutunun CLR tipini hiç tanımadığı bir kayıt türü.</summary>
    private static void AddUnknownType(DefinitionSnapshotSectionDto ingredients, int rowCount)
    {
        var parsed = JsonSerializer.Deserialize<BootstrapSectionContent>(ingredients.Content, BootstrapJson.Options)!;
        parsed.Entities["Restaurant.Gelecek.YeniKayitTuru"] = Enumerable.Range(0, rowCount)
            .Select(_ => new BootstrapRow
            {
                Values = { ["Id"] = JsonSerializer.SerializeToElement(Guid.NewGuid()) }
            })
            .ToList();
        ingredients.Content = JsonSerializer.SerializeToUtf8Bytes(parsed, BootstrapJson.Options);
        ingredients.RecordCount += rowCount;
    }

    private async Task ApplyCatalogAsync(CatalogSnapshotDto snapshot)
    {
        var applier = GetRequiredService<ICatalogSnapshotApplier>();
        await WithUnitOfWorkAsync(async () =>
        {
            GetRequiredService<ICurrentOrganizationUnit>().Change(BranchId);
            await applier.ApplyAsync(snapshot);
        });
    }

    private async Task<DefinitionSnapshotContentDto> ExportAsync(
        Action<DefinitionSnapshotSectionDto> changeIngredients)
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

        changeIngredients(content.Sections.Single(x => x.Name == DefinitionSyncConsts.IngredientsSection));

        return content;
    }

    private static SyncChangeFeedEnvelopeDto Change(long sequence, string kind) => new()
    {
        Id = Guid.NewGuid(),
        Sequence = sequence,
        ProjectionKind = kind,
        ProjectionId = Guid.NewGuid(),
        Operation = SyncChangeFeedOperation.Upsert,
        OccurredAt = DateTime.UtcNow
    };

    private static CatalogSnapshotDto SnapshotWithProduct(out Guid productId, out Guid variantId)
    {
        productId = Guid.NewGuid();
        variantId = Guid.NewGuid();
        var categoryId = Guid.NewGuid();

        return new CatalogSnapshotDto
        {
            Accepted = true,
            IsFullSnapshot = true,
            ServerTime = DateTime.UtcNow,
            Version = DateTime.UtcNow,
            Categories =
            {
                new CatalogCategoryDto
                {
                    Id = categoryId,
                    Name = "Kategori",
                    Code = $"KAT-{categoryId:N}"[..12],
                    IsActive = true
                }
            },
            Products =
            {
                new CatalogProductDto
                {
                    Id = productId,
                    Name = "Bilinmeyen alanlı ürün",
                    Code = $"URN-{productId:N}"[..12],
                    CategoryId = categoryId,
                    IsActive = true,
                    IsAvailableInMenu = true,
                    Variants =
                    {
                        new CatalogProductVariantDto
                        {
                            Id = variantId,
                            Code = $"VAR-{variantId:N}"[..12],
                            Price = 42m,
                            Currency = "TRY",
                            Unit = "Adet",
                            IsActive = true,
                            IsDefault = true,
                            IsAvailableForSale = true
                        }
                    }
                }
            }
        };
    }
}
