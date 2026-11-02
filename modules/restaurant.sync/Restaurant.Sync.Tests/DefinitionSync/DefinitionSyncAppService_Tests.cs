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

/// <summary>Bulut tanım aynasının kimlik, kapsam ve idempotentlik sözleşmesi.</summary>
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
        // Alan tanım kanalıyla kutuya aynalanır (korumayı bulut çalıştırır; kutunun kopyası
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

    /// <summary>
    /// Kanal kiracının bütün tedarikçilerini (silinmiş dâhil) ve yalnız kutunun şubesinin
    /// gönderilmiş siparişlerini taşır. Komşu şubenin siparişi içerikte bulunmaz (izolasyon).
    /// </summary>
    [Fact]
    public async Task Snapshot_Should_Carry_All_Suppliers_And_Only_Own_Sent_Purchase_Orders()
    {
        var branchId = Guid.NewGuid();
        var otherBranchId = Guid.NewGuid();
        var (boxId, credential) = await ProvisionBoxAsync(branchId);
        await EnableChannelAsync();

        var definition = new IngredientDefinition(
            Guid.NewGuid(), "Domates", "REST344-DOMATES", UnitOfMeasure.Kilogram);
        var supplier = new Supplier(Guid.NewGuid(), "Kullanılmayan tedarikçi", "1234500001", "REST344-S1");
        var deletedSupplier = new Supplier(Guid.NewGuid(), "Silinen tedarikçi", "1234500002", "REST344-S2");
        var price = new SupplierIngredient(
            Guid.NewGuid(), supplier.Id, definition.Id, 12m, 1m, "TRY", "kg", new DateTime(2026, 1, 1));

        var ownSent = SentOrder(branchId, supplier.Id, definition.Id, "REST344-OWN-SENT");
        var ownDraft = new PurchaseOrder(Guid.NewGuid(), branchId, supplier.Id, "REST344-OWN-DRAFT", DateTime.UtcNow, "TRY");
        var foreignSent = SentOrder(otherBranchId, supplier.Id, definition.Id, "REST344-FOREIGN-SENT");

        await WithUnitOfWorkAsync(async () =>
            await GetRequiredService<IRepository<IngredientDefinition, Guid>>()
                .InsertAsync(definition, autoSave: true));
        await WithUnitOfWorkAsync(async () =>
        {
            var suppliers = GetRequiredService<IRepository<Supplier, Guid>>();
            await suppliers.InsertAsync(supplier, autoSave: true);
            await suppliers.InsertAsync(deletedSupplier, autoSave: true);
            await GetRequiredService<IRepository<SupplierIngredient, Guid>>().InsertAsync(price, autoSave: true);
        });
        // Satınalma siparişi, transfer ve mal kabul kutudan olay olarak akar; buluttaki hazırlık olay yazmaz.
        using (AsCloudWrite())
        await WithUnitOfWorkAsync(async () =>
        {
            await GetRequiredService<IRepository<Supplier, Guid>>().DeleteAsync(deletedSupplier.Id, autoSave: true);
            var orders = GetRequiredService<IRepository<PurchaseOrder, Guid>>();
            await orders.InsertAsync(ownSent, autoSave: true);
            await orders.InsertAsync(ownDraft, autoSave: true);
            await orders.InsertAsync(foreignSent, autoSave: true);
        });

        var result = await _sync.GetDefinitionsAsync(Request(boxId, credential));
        var snapshot = DefinitionSnapshotSerializer.Deserialize(result.Content);

        var suppliersSection = Section(snapshot, DefinitionSyncConsts.SuppliersSection);
        var supplierRows = RowsOf<Supplier>(suppliersSection);
        supplierRows.Select(IdOf).ShouldContain(supplier.Id);
        supplierRows.Single(x => IdOf(x) == deletedSupplier.Id)
            .Values[nameof(Supplier.IsDeleted)].GetBoolean().ShouldBeTrue();
        RowsOf<SupplierIngredient>(suppliersSection).Select(IdOf).ShouldContain(price.Id);

        var orderRows = RowsOf<PurchaseOrder>(Section(snapshot, DefinitionSyncConsts.PurchaseOrdersSection));
        orderRows.Select(IdOf).ShouldBe(new[] { ownSent.Id });
        orderRows.Single().Owned[nameof(PurchaseOrder.Lines)].Count.ShouldBe(2);
    }

    private static PurchaseOrder SentOrder(Guid branchId, Guid supplierId, Guid definitionId, string number)
    {
        var order = new PurchaseOrder(Guid.NewGuid(), branchId, supplierId, number, DateTime.UtcNow, "TRY");
        order.AddLine(definitionId, 5m, "kg", 10m, 1m);
        order.AddLine(definitionId, 3m, "kg", 20m, 1m);
        order.SubmitForApproval();
        order.Approve(Guid.NewGuid(), DateTime.UtcNow);
        order.MarkAsSent();
        return order;
    }

    /* Transfer bölümü: gönderilmiş transferin hepsi, kapanmış transferin kapanışından sonraki 30 günü. */

    [Fact]
    public async Task Should_Include_Transfer_Cancelled_29_Days_Ago()
    {
        var (branchId, request) = await ArrangeTransferChannelAsync();
        var transfer = await InsertTransferAsync(branchId, Guid.NewGuid(), t => t.Cancel(Now.AddDays(-29)), send: true);

        (await TransferIdsAsync(request)).ShouldContain(transfer.Id);
    }

    [Fact]
    public async Task Should_Exclude_Transfer_Cancelled_31_Days_Ago()
    {
        var (branchId, request) = await ArrangeTransferChannelAsync();
        var transfer = await InsertTransferAsync(branchId, Guid.NewGuid(), t => t.Cancel(Now.AddDays(-31)), send: true);

        (await TransferIdsAsync(request)).ShouldNotContain(transfer.Id);
    }

    [Fact]
    public async Task Should_Exclude_Transfer_Received_31_Days_Ago()
    {
        var (branchId, request) = await ArrangeTransferChannelAsync();
        var transfer = await InsertTransferAsync(Guid.NewGuid(), branchId,
            t => t.Receive(Guid.NewGuid(), Now.AddDays(-31), t.Lines.ToDictionary(x => x.Id, x => x.SentQuantity)), send: true);

        (await TransferIdsAsync(request)).ShouldNotContain(transfer.Id);
    }

    [Fact]
    public async Task Should_Include_Sent_Transfer_Created_60_Days_Ago()
    {
        var (branchId, request) = await ArrangeTransferChannelAsync();
        var transfer = await InsertTransferAsync(Guid.NewGuid(), branchId, _ => { }, send: true, createdAt: Now.AddDays(-60));

        (await TransferIdsAsync(request)).ShouldContain(transfer.Id);
    }

    [Fact]
    public async Task Should_Exclude_Draft_Transfer()
    {
        var (branchId, request) = await ArrangeTransferChannelAsync();
        var transfer = await InsertTransferAsync(branchId, Guid.NewGuid(), _ => { }, send: false);

        (await TransferIdsAsync(request)).ShouldNotContain(transfer.Id);
    }

    [Fact]
    public async Task Should_Exclude_Transfer_Of_Other_Branches()
    {
        var (_, request) = await ArrangeTransferChannelAsync();
        var transfer = await InsertTransferAsync(Guid.NewGuid(), Guid.NewGuid(), _ => { }, send: true);

        (await TransferIdsAsync(request)).ShouldNotContain(transfer.Id);
    }

    [Fact]
    public async Task Should_Exclude_Transfer_Of_Other_Tenant()
    {
        var (branchId, request) = await ArrangeTransferChannelAsync();
        var transfer = await InsertTransferAsync(Guid.NewGuid(), branchId, _ => { }, send: true, tenantId: Guid.NewGuid());

        (await TransferIdsAsync(request)).ShouldNotContain(transfer.Id);
    }

    private DateTime Now => GetRequiredService<Volo.Abp.Timing.IClock>().Now;

    private async Task<(Guid BranchId, DefinitionSyncRequestDto Request)> ArrangeTransferChannelAsync()
    {
        var branchId = Guid.NewGuid();
        var (boxId, credential) = await ProvisionBoxAsync(branchId);
        await EnableChannelAsync();
        return (branchId, Request(boxId, credential));
    }

    /// <summary>Bulutta duran tek satırlı transfer.</summary>
    private async Task<StockTransfer> InsertTransferAsync(Guid source, Guid destination, Action<StockTransfer> close,
        bool send, DateTime? createdAt = null, Guid? tenantId = null)
    {
        var code = Guid.NewGuid().ToString("N")[..8];
        using var tenant = GetRequiredService<Volo.Abp.MultiTenancy.ICurrentTenant>().Change(tenantId);
        var definition = new IngredientDefinition(Guid.NewGuid(), $"Transfer {code}", $"TRF-{code}", UnitOfMeasure.Kilogram);
        var transfer = new StockTransfer(Guid.NewGuid(), source, destination, $"TR-{code}");

        await WithUnitOfWorkAsync(async () =>
            await GetRequiredService<IRepository<IngredientDefinition, Guid>>().InsertAsync(definition, autoSave: true));

        transfer.AddLines(new[] { (definition.Id, 3m, "kg") });
        if (send)
        {
            transfer.Send(Guid.NewGuid(), Now, transfer.Lines.ToDictionary(x => x.IngredientDefinitionId, _ => 2m));
        }

        // Satır kimliği kaydedilince oluşur; teslim satır kimliğiyle yapıldığı için kapanış kayıttan sonradır.
        using (AsCloudWrite())
        {
            await WithUnitOfWorkAsync(async () =>
                await GetRequiredService<IRepository<StockTransfer, Guid>>().InsertAsync(transfer, autoSave: true));
            await WithUnitOfWorkAsync(async () =>
            {
                var repository = GetRequiredService<IRepository<StockTransfer, Guid>>();
                var stored = await repository.GetAsync(transfer.Id);
                close(stored);
                if (createdAt.HasValue)
                {
                    Volo.Abp.ObjectHelper.TrySetProperty(stored, x => x.CreationTime, () => createdAt.Value);
                }

                await repository.UpdateAsync(stored, autoSave: true);
            });
        }

        return transfer;
    }

    private async Task<Guid[]> TransferIdsAsync(DefinitionSyncRequestDto request)
    {
        var result = await _sync.GetDefinitionsAsync(request);
        var section = Section(DefinitionSnapshotSerializer.Deserialize(result.Content), DefinitionSyncConsts.StockTransfersSection);
        var content = JsonSerializer.Deserialize<BootstrapSectionContent>(section.Content, BootstrapJson.Options)!;

        return content.Entities.TryGetValue(typeof(StockTransfer).FullName!, out var rows)
            ? rows.Select(IdOf).ToArray()
            : Array.Empty<Guid>();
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
            await ActivateBoxForTestAsync(box.Id);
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
