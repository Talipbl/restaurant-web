using Restaurant.Inventory;
using Restaurant.Inventory.Entities;
using Restaurant.Recipes;
using Restaurant.Sync.Bootstrap;
using Restaurant.Sync.Definition;
using Restaurant.Sync.Dtos;
using Restaurant.Sync.Entities;
using Restaurant.Sync.Runtime;
using Restaurant.Sync.Tests.Bootstrap;
using Shouldly;
using System;
using System.Linq;
using System.Threading.Tasks;
using Volo.Abp.Domain.Repositories;
using Xunit;

namespace Restaurant.Sync.Tests.DefinitionSync;

/// <summary>Tanım kanalının kutu tarafı: parça, bütünlük, watermark ve stok sahipliği testleri.</summary>
public class DefinitionSyncService_Tests : SyncIntegrationTestBase
{
    private readonly DefinitionSyncService _service;
    private readonly FakeDefinitionSyncClient _client;
    private readonly FakeBranchBoxIdentityStore _identityStore;
    private readonly BootstrapExportDefinitions _definitions;
    private readonly IRepository<DefinitionSyncState, Guid> _stateRepository;

    public DefinitionSyncService_Tests()
    {
        _service = GetRequiredService<DefinitionSyncService>();
        _client = GetRequiredService<FakeDefinitionSyncClient>();
        _identityStore = GetRequiredService<FakeBranchBoxIdentityStore>();
        _definitions = GetRequiredService<BootstrapExportDefinitions>();
        _stateRepository = GetRequiredService<IRepository<DefinitionSyncState, Guid>>();

        _client.Reset();
        _identityStore.Provision(Guid.NewGuid(), SyncTestData.BranchId, activationPending: false);
    }

    [Fact]
    public async Task Two_Batches_Should_Apply_Atomically_Without_Touching_Stock()
    {
        var definition = new IngredientDefinition(
            Guid.NewGuid(), "Bulut unu", "REST327-APPLY", UnitOfMeasure.Kilogram);
        definition.AddUnitConversion(UnitOfMeasure.Gram, isForRecipe: true);
        definition.SetAllergenInfo(AllergenType.Gluten, 3m, 1m, 0m, 2m);
        var ingredient = new Ingredient(Guid.NewGuid(), definition.Id, unitCost: 12m)
        {
            OrganizationUnitId = SyncTestData.BranchId
        };
        ingredient.AdjustStock(42m, "Test başlangıç bakiyesi");
        var recipe = new Recipe(Guid.NewGuid(), null, name: "Bulut reçetesi");

        await WithUnitOfWorkAsync(async () =>
            await GetRequiredService<IRepository<IngredientDefinition, Guid>>()
                .InsertAsync(definition, autoSave: true));
        await WithUnitOfWorkAsync(async () =>
        {
            await GetRequiredService<IRepository<Ingredient, Guid>>()
                .InsertAsync(ingredient, autoSave: true);
            await GetRequiredService<IRepository<Recipe, Guid>>()
                .InsertAsync(recipe, autoSave: true);
        });

        var content = await ExportAsync();
        var bytes = DefinitionSnapshotSerializer.Serialize(content);
        var hash = DefinitionSnapshotSerializer.ComputeHash(bytes);
        var version = DateTime.UtcNow;

        // Yerelde sapma ve kutuya ait stok hareketi: snapshot yalnız ilk ikisini düzeltmeli.
        await WithUnitOfWorkAsync(async () =>
        {
            var localDefinition = await GetRequiredService<IRepository<IngredientDefinition, Guid>>()
                .GetAsync(definition.Id);
            localDefinition.SetName("Yerel sapma");
            localDefinition.RemoveUnitConversion(UnitOfMeasure.Gram.Code);
            localDefinition.SetAllergenInfo(AllergenType.None, null, null, null, null);
            await GetRequiredService<IRepository<IngredientDefinition, Guid>>()
                .UpdateAsync(localDefinition, autoSave: true);

            var localRecipe = await GetRequiredService<IRepository<Recipe, Guid>>().GetAsync(recipe.Id);
            localRecipe.SetName("Yerel reçete sapması");
            await GetRequiredService<IRepository<Recipe, Guid>>()
                .UpdateAsync(localRecipe, autoSave: true);

            var localIngredient = await GetRequiredService<IRepository<Ingredient, Guid>>()
                .GetAsync(ingredient.Id);
            localIngredient.AdjustStock(8m, "Snapshot sonrası yerel satış");
            await GetRequiredService<IRepository<Ingredient, Guid>>()
                .UpdateAsync(localIngredient, autoSave: true);
        });

        var split = Math.Max(1, bytes.Length / 2);
        _client.Enqueue(Batch(version, hash, 0, 2, bytes[..split]));
        _client.Enqueue(Batch(version, hash, 1, 2, bytes[split..]));

        var result = await _service.RunOnceAsync();

        result.IsSuccess.ShouldBeTrue(result.Error);
        _client.FetchCount.ShouldBe(2);
        _client.LastExpectedHash.ShouldBe(hash);
        _client.LastBatchIndex.ShouldBe(1);

        await WithUnitOfWorkAsync(async () =>
        {
            (await GetRequiredService<IRepository<IngredientDefinition, Guid>>()
                .GetAsync(definition.Id, includeDetails: true)).ShouldSatisfyAllConditions(
                    x => x.Name.ShouldBe("Bulut unu"),
                    x => x.AllergenTags.ShouldBe(AllergenType.Gluten),
                    x => x.UnitConversions.Single().AlternativeUnit.Code.ShouldBe("g"));
            (await GetRequiredService<IRepository<Recipe, Guid>>()
                .GetAsync(recipe.Id)).Name.ShouldBe("Bulut reçetesi");
            (await GetRequiredService<IRepository<Ingredient, Guid>>()
                .GetAsync(ingredient.Id)).CurrentStock.ShouldBe(50m);
        });

        (await ReadStateAsync())!.AppliedHash.ShouldBe(hash);

        _client.Enqueue(new DefinitionSyncBatchDto
        {
            Accepted = true,
            IsEnabled = true,
            IsUnchanged = true,
            Hash = hash,
            Version = version.AddMinutes(1),
            ServerTime = version.AddMinutes(1)
        });

        (await _service.RunOnceAsync()).AppliedRecordCount.ShouldBe(0);
        _client.LastKnownHash.ShouldBe(hash);
    }

    [Fact]
    public async Task Corrupted_Content_Should_Not_Advance_Watermark()
    {
        var bytes = DefinitionSnapshotSerializer.Serialize(await ExportAsync());
        var version = DateTime.UtcNow;
        _client.Enqueue(Batch(version, new string('0', 64), 0, 1, bytes));

        var result = await _service.RunOnceAsync();

        result.IsSuccess.ShouldBeFalse();
        var state = await ReadStateAsync();
        state.ShouldNotBeNull();
        state!.AppliedHash.ShouldBeNull();
        state.LastSyncedVersion.ShouldBeNull();
        state.ConsecutiveFailureCount.ShouldBe(1);
    }

    [Fact]
    public async Task Changed_Snapshot_Between_Batches_Should_Not_Advance_Watermark()
    {
        var bytes = DefinitionSnapshotSerializer.Serialize(await ExportAsync());
        var hash = DefinitionSnapshotSerializer.ComputeHash(bytes);
        var version = DateTime.UtcNow;
        var split = Math.Max(1, bytes.Length / 2);
        _client.Enqueue(Batch(version, hash, 0, 2, bytes[..split]));
        var reset = Batch(version, hash, 0, 2, Array.Empty<byte>());
        reset.ResetRequired = true;
        _client.Enqueue(reset);

        var result = await _service.RunOnceAsync();

        result.IsSuccess.ShouldBeFalse();
        (await ReadStateAsync())!.AppliedHash.ShouldBeNull();
    }

    [Fact]
    public async Task Protocol_Mismatch_Should_Be_Distinguished_And_Not_Advance_Watermark()
    {
        _client.Enqueue(new DefinitionSyncBatchDto
        {
            Accepted = false,
            ProtocolVersion = DefinitionSyncConsts.ProtocolVersion + 1,
            ServerTime = DateTime.UtcNow
        });

        var result = await _service.RunOnceAsync();

        result.IsSuccess.ShouldBeFalse();
        result.IsProtocolMismatch.ShouldBeTrue();
        result.IsRevoked.ShouldBeFalse();
        result.Error.ShouldContain("Sözleşme sürümü uyuşmuyor");

        var state = await ReadStateAsync();
        state.ShouldNotBeNull();
        state!.AppliedHash.ShouldBeNull();
        state.ConsecutiveFailureCount.ShouldBe(1);
    }

    /// <summary>
    /// bkz. REST-331 - aktivasyon öncesi alınan "Kutu tanınmadı" hataları, kanal kiracıda kapalı
    /// çıkınca temizlenmeli (bkz. ConfigurationSyncService_Tests). Başarı sayılmaz: LastSuccessAt boş.
    /// </summary>
    [Fact]
    public async Task Disabled_Channel_Should_Clear_Failures_Accumulated_Before_Activation()
    {
        _client.Enqueue(new DefinitionSyncBatchDto
        {
            Accepted = false,
            ProtocolVersion = DefinitionSyncConsts.ProtocolVersion,
            ServerTime = DateTime.UtcNow
        });

        (await _service.RunOnceAsync()).IsSuccess.ShouldBeFalse();
        (await ReadStateAsync())!.ConsecutiveFailureCount.ShouldBe(1);

        _client.Enqueue(new DefinitionSyncBatchDto
        {
            Accepted = true,
            IsEnabled = false,
            ProtocolVersion = DefinitionSyncConsts.ProtocolVersion,
            ServerTime = DateTime.UtcNow
        });

        (await _service.RunOnceAsync()).IsDisabled.ShouldBeTrue();

        var state = await ReadStateAsync();
        state.ShouldNotBeNull();
        state!.ConsecutiveFailureCount.ShouldBe(0);
        state.LastError.ShouldBeNull();
        state.LastSuccessAt.ShouldBeNull();
    }

    private async Task<DefinitionSnapshotContentDto> ExportAsync()
    {
        var result = new DefinitionSnapshotContentDto();
        await WithUnitOfWorkAsync(async () =>
        {
            var context = new BootstrapExportContext(
                Guid.NewGuid(), Guid.NewGuid(), null, SyncTestData.BranchId, DateTime.UtcNow, null);
            foreach (var name in new[]
                     {
                         DefinitionSyncConsts.IngredientsSection,
                         DefinitionSyncConsts.RecipesSection
                     })
            {
                var section = await _definitions.Find(name)!.ExportAsync(context);
                result.Sections.Add(new DefinitionSnapshotSectionDto
                {
                    Name = name,
                    RecordCount = section.RecordCount,
                    Content = section.Content
                });
            }
        });
        return result;
    }

    private static DefinitionSyncBatchDto Batch(
        DateTime version, string hash, int index, int count, byte[] content) => new()
    {
        Accepted = true,
        IsEnabled = true,
        Version = version,
        ServerTime = version,
        Hash = hash,
        BatchIndex = index,
        BatchCount = count,
        Content = content
    };

    private async Task<DefinitionSyncState?> ReadStateAsync()
    {
        DefinitionSyncState? state = null;
        await WithUnitOfWorkAsync(async () =>
        {
            var query = await _stateRepository.GetQueryableAsync();
            state = query.FirstOrDefault(x => x.OrganizationUnitId == SyncTestData.BranchId);
        });
        return state;
    }
}
