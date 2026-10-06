using Restaurant.Devices.Services;
using Restaurant.Inventory;
using Restaurant.Inventory.Entities;
using Restaurant.Recipes;
using Restaurant.Sync.Bootstrap;
using Restaurant.Sync.Bootstrap.Payloads;
using Restaurant.Sync.Configuration;
using Restaurant.Sync.Definition;
using Restaurant.Sync.Dtos;
using Restaurant.Sync.Services;
using Shouldly;
using System;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;
using Volo.Abp.Domain.Repositories;
using Volo.Abp.SettingManagement;
using Xunit;

namespace Restaurant.Sync.Tests.DefinitionSync;

/// <summary>REST-327 bulut tanım aynasının kimlik, kapsam ve idempotentlik sözleşmesi.</summary>
public class DefinitionSyncAppService_Tests : SyncIntegrationTestBase
{
    private readonly IDefinitionSyncAppService _sync;
    private readonly BranchBoxManager _boxManager;
    private readonly ISettingManager _settingManager;

    public DefinitionSyncAppService_Tests()
    {
        _sync = GetRequiredService<IDefinitionSyncAppService>();
        _boxManager = GetRequiredService<BranchBoxManager>();
        _settingManager = GetRequiredService<ISettingManager>();
    }

    [Fact]
    public async Task Channel_Should_Be_Disabled_By_Default()
    {
        var (boxId, credential) = await ProvisionBoxAsync(Guid.NewGuid());

        var result = await _sync.GetDefinitionsAsync(Request(boxId, credential));

        result.Accepted.ShouldBeTrue();
        result.IsEnabled.ShouldBeFalse();
        result.Hash.ShouldBeEmpty();
        result.Content.ShouldBeEmpty();
    }

    [Fact]
    public async Task Unknown_Box_And_Wrong_Credential_Should_Not_Receive_Content()
    {
        var unknown = await _sync.GetDefinitionsAsync(Request(Guid.NewGuid(), "yok"));
        unknown.Accepted.ShouldBeFalse();
        unknown.Content.ShouldBeEmpty();

        var (boxId, _) = await ProvisionBoxAsync(Guid.NewGuid());
        var wrongCredential = await _sync.GetDefinitionsAsync(Request(boxId, "yanlış"));
        wrongCredential.Accepted.ShouldBeFalse();
        wrongCredential.Content.ShouldBeEmpty();
    }

    [Fact]
    public async Task Protocol_Mismatch_Should_Report_Server_Protocol_Without_Content()
    {
        var (boxId, credential) = await ProvisionBoxAsync(Guid.NewGuid());
        var request = Request(boxId, credential);
        request.ProtocolVersion = DefinitionSyncConsts.ProtocolVersion + 1;

        var result = await _sync.GetDefinitionsAsync(request);

        result.Accepted.ShouldBeFalse();
        result.IsRevoked.ShouldBeFalse();
        result.ProtocolVersion.ShouldBe(DefinitionSyncConsts.ProtocolVersion);
        result.ServerTime.ShouldNotBe(default);
        result.Content.ShouldBeEmpty();
    }

    [Fact]
    public async Task Snapshot_Should_Carry_Full_Definitions_And_Only_Applicable_Recipes()
    {
        var branchId = Guid.NewGuid();
        var otherBranchId = Guid.NewGuid();
        var (boxId, credential) = await ProvisionBoxAsync(branchId);
        await EnableChannelAsync();

        var definition = new IngredientDefinition(
            Guid.NewGuid(), "Un", "REST327-UN", UnitOfMeasure.Kilogram);
        definition.AddUnitConversion(UnitOfMeasure.Gram, isForRecipe: true);
        definition.SetAllergenInfo(AllergenType.Gluten, 3m, 1m, 0m, 2m);
        // REST-341: alan tanım kanalıyla kutuya aynalanır (korumayı bulut çalıştırır; kutunun kopyası
        // bulutla aynı kalmalı).
        var consumptionChangedAt = new DateTime(2026, 10, 6, 12, 30, 0);
        definition.MarkConsumptionChanged(consumptionChangedAt);

        var applicable = new Recipe(
            Guid.NewGuid(), null, name: "Şube reçetesi",
            organizationUnitIds: new[] { branchId, otherBranchId });
        var foreign = new Recipe(
            Guid.NewGuid(), null, name: "Başka şube",
            organizationUnitIds: new[] { otherBranchId });

        // IngredientDefinition ve Recipe ayrı modül DbContext'lerinde; test SQLite'ında FK
        // görünürlüğünü üretimdeki commit sırası gibi iki UoW ile kuruyoruz.
        await WithUnitOfWorkAsync(async () =>
            await GetRequiredService<IRepository<IngredientDefinition, Guid>>()
                .InsertAsync(definition, autoSave: true));
        await WithUnitOfWorkAsync(async () =>
        {
            var recipes = GetRequiredService<IRepository<Recipe, Guid>>();
            await recipes.InsertAsync(applicable, autoSave: true);
            await recipes.InsertAsync(foreign, autoSave: true);
        });

        var result = await _sync.GetDefinitionsAsync(Request(boxId, credential));

        result.Accepted.ShouldBeTrue();
        result.IsEnabled.ShouldBeTrue();
        result.Hash.ShouldNotBeNullOrWhiteSpace();
        result.BatchCount.ShouldBe(1);

        var snapshot = DefinitionSnapshotSerializer.Deserialize(result.Content);
        var ingredients = Section(snapshot, DefinitionSyncConsts.IngredientsSection);
        var ingredientRow = RowsOf<IngredientDefinition>(ingredients).Single(x => IdOf(x) == definition.Id);
        ingredientRow.Values[nameof(IngredientDefinition.AllergenTags)].GetInt64()
            .ShouldBe((long)AllergenType.Gluten);
        ingredientRow.Values[nameof(IngredientDefinition.ConsumptionChangedAt)].GetDateTime()
            .ShouldBe(consumptionChangedAt);
        var conversionRow = ingredientRow.Owned[nameof(IngredientDefinition.UnitConversions)].Single();
        ingredientRow.Owned[nameof(IngredientDefinition.BaseUnit)].Single()
            .Values[nameof(UnitOfMeasure.Code)].GetString().ShouldBe("kg");
        conversionRow.Owned[nameof(IngredientUnitConversion.AlternativeUnit)].Single()
            .Values[nameof(UnitOfMeasure.Code)].GetString().ShouldBe("g");

        var recipesSection = Section(snapshot, DefinitionSyncConsts.RecipesSection);
        var recipeRows = RowsOf<Recipe>(recipesSection);
        recipeRows.Select(IdOf).ShouldContain(applicable.Id);
        recipeRows.Select(IdOf).ShouldNotContain(foreign.Id);
        var recipeRow = recipeRows.Single(x => IdOf(x) == applicable.Id);
        recipeRow.Owned[nameof(Recipe.OrganizationUnits)].Select(x =>
                x.Values[nameof(RecipeOrganizationUnit.OrganizationUnitId)].GetGuid())
            .ShouldBe(new[] { branchId });
    }

    [Fact]
    public async Task Applied_Hash_Should_Enable_Unchanged_Shortcut()
    {
        var (boxId, credential) = await ProvisionBoxAsync(Guid.NewGuid());
        await EnableChannelAsync();

        var first = await _sync.GetDefinitionsAsync(Request(boxId, credential));
        var second = await _sync.GetDefinitionsAsync(Request(boxId, credential, first.Hash));

        second.Accepted.ShouldBeTrue();
        second.IsUnchanged.ShouldBeTrue();
        second.Hash.ShouldBe(first.Hash);
        second.Content.ShouldBeEmpty();
    }

    private static DefinitionSyncRequestDto Request(
        Guid boxId, string credential, string? knownHash = null) => new()
    {
        BoxId = boxId,
        Credential = credential,
        ProtocolVersion = DefinitionSyncConsts.ProtocolVersion,
        KnownHash = knownHash
    };

    private Task EnableChannelAsync() => WithUnitOfWorkAsync(() =>
        _settingManager.SetAsync(
            SyncSettings.DefinitionSyncEnabled,
            "true",
            ConfigurationSyncConsts.TenantProviderName,
            providerKey: null,
            forceToSet: true));

    private async Task<(Guid BoxId, string Credential)> ProvisionBoxAsync(Guid organizationUnitId)
    {
        var result = (Guid.Empty, string.Empty);
        await WithUnitOfWorkAsync(async () =>
        {
            var box = await _boxManager.CreateAsync(organizationUnitId, $"Kutu {organizationUnitId:N}");
            var token = await _boxManager.IssueEnrollmentTokenAsync(box.Id);
            var (enrolled, credential) = await _boxManager.EnrollAsync(box.Id, token);
            result = (enrolled.Id, credential);
        });
        return result;
    }

    private static DefinitionSnapshotSectionDto Section(
        DefinitionSnapshotContentDto snapshot, string name) =>
        snapshot.Sections.Single(x => x.Name == name);

    private static BootstrapRow[] RowsOf<TEntity>(DefinitionSnapshotSectionDto section) =>
        JsonSerializer.Deserialize<BootstrapSectionContent>(section.Content, BootstrapJson.Options)!
            .Entities[typeof(TEntity).FullName!].ToArray();

    private static Guid IdOf(BootstrapRow row) => row.Values["Id"].GetGuid();
}
