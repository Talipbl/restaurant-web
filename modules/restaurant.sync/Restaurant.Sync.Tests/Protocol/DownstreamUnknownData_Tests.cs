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
