using Restaurant.Inventory;
using Restaurant.Inventory.Entities;
using Restaurant.Shared.Organizations;
using Restaurant.Recipes;
using Restaurant.Sync.Bootstrap;
using Restaurant.Sync.Definition;
using Restaurant.Sync.Dtos;
using Restaurant.Sync.Entities;
using Restaurant.Sync.Events;
using Microsoft.Extensions.Options;
using Restaurant.Sync.Runtime;
using Restaurant.Sync.Tests.Bootstrap;
using Shouldly;
using System;
using System.Linq;
using System.Threading.Tasks;
using Volo.Abp;
using Volo.Abp.Data;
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

    /* Spec 0009 AC-12b: aşağı kanalın kutuya yazdığı veri buluta olay olarak geri gitmez. */

    [Fact]
    public async Task Applying_Definitions_With_The_Event_Pipeline_Enabled_Should_Not_Write_Events()
    {
        var definition = new IngredientDefinition(
            Guid.NewGuid(), "Olay üretmeyen un", "REST351-DOWN", UnitOfMeasure.Kilogram);
        var ingredient = new Ingredient(Guid.NewGuid(), definition.Id, unitCost: 5m)
        {
            OrganizationUnitId = SyncTestData.BranchId
        };
        await WithUnitOfWorkAsync(async () =>
        {
            await GetRequiredService<IRepository<IngredientDefinition, Guid>>().InsertAsync(definition, autoSave: true);
            await GetRequiredService<IRepository<Ingredient, Guid>>().InsertAsync(ingredient, autoSave: true);
        });
        var bytes = DefinitionSnapshotSerializer.Serialize(await ExportAsync(includePurchasing: true));
        var hash = DefinitionSnapshotSerializer.ComputeHash(bytes);
        _client.Enqueue(Batch(DateTime.UtcNow, hash, 0, 1, bytes));

        var result = await _service.RunOnceAsync();

        result.IsSuccess.ShouldBeTrue(result.Error);
        result.AppliedRecordCount.ShouldBeGreaterThan(0);
        using (GetRequiredService<IDataFilter>().Disable<IMultiOrganizationUnit>())
        {
            await WithUnitOfWorkAsync(async () =>
                (await GetRequiredService<IRepository<SyncEventOutbox, Guid>>().GetCountAsync()).ShouldBe(0));
        }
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
    /// Aktivasyon öncesi alınan "Kutu tanınmadı" hataları, kanal kiracıda kapalı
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

    /* ========================================
     * SATINALMA (spec 0005)
     * ======================================== */

    // Test host'u tek veritabanıdır: önce bulut hâli export edilir, sonra aynı veritabanı kutunun
    // hâline getirilir (kayıt silinir ya da şube yazması yapılır) ve içerik uygulanır.

    [Fact]
    public async Task Sent_Purchase_Order_Missing_On_Box_Should_Be_Added_With_Same_Line_Ids()
    {
        var seed = await SeedPurchasingAsync("REST344-NEW");
        var cloudLineIds = await ReadLineIdsAsync(seed.OrderId);
        var content = await ExportAsync(includePurchasing: true);

        await WithUnitOfWorkAsync(() =>
            GetRequiredService<IRepository<PurchaseOrder, Guid>>().HardDeleteAsync(x => x.Id == seed.OrderId));
        (await FindOrderAsync(seed.OrderId)).ShouldBeNull();

        (await ApplyAsync(content)).IsSuccess.ShouldBeTrue();

        var order = await FindOrderAsync(seed.OrderId);
        order.ShouldNotBeNull();
        order!.Status.ShouldBe(PurchaseOrderStatus.Sent);
        (await ReadLineIdsAsync(seed.OrderId)).ShouldBe(cloudLineIds);

        // Buluttan inen sipariş kutunun işlemi değildir; buluta olay olarak geri gönderilmez.
        await WithUnitOfWorkAsync(async () =>
            (await GetRequiredService<IRepository<Restaurant.Sync.Entities.SyncEventOutbox, Guid>>()
                .CountAsync(x => x.StreamId == $"PurchaseOrder/{seed.OrderId}")).ShouldBe(0));
    }

    [Fact]
    public async Task Box_Receipts_On_Purchase_Order_Should_Survive_Repeated_Snapshots()
    {
        var seed = await SeedPurchasingAsync("REST344-PARTIAL");
        var content = await ExportAsync(includePurchasing: true);
        var lineId = (await ReadLineIdsAsync(seed.OrderId)).First();

        await UpdateOrderAsync(seed.OrderId, order => order.RegisterGoodsReceiptLine(lineId, 2m));

        (await ApplyAsync(content)).IsSuccess.ShouldBeTrue();
        (await ApplyAsync(content)).IsSuccess.ShouldBeTrue();

        var order = await FindOrderAsync(seed.OrderId);
        order!.Status.ShouldBe(PurchaseOrderStatus.Sent);
        order.Lines.Single(x => x.Id == lineId).ReceivedQuantity.ShouldBe(2m);
    }

    [Fact]
    public async Task Purchase_Order_Closed_On_Box_Should_Stay_Closed_When_Cloud_Still_Shows_Sent()
    {
        var seed = await SeedPurchasingAsync("REST344-CLOSED");
        var content = await ExportAsync(includePurchasing: true);

        await UpdateOrderAsync(seed.OrderId, order => order.Close());

        (await ApplyAsync(content)).IsSuccess.ShouldBeTrue();

        (await FindOrderAsync(seed.OrderId))!.Status.ShouldBe(PurchaseOrderStatus.Closed);
    }

    [Fact]
    public async Task Supplier_And_Price_Added_After_Bootstrap_Should_Reach_Box()
    {
        var seed = await SeedPurchasingAsync("REST344-SUP", withOrder: false);
        var content = await ExportAsync(includePurchasing: true);

        await WithUnitOfWorkAsync(async () =>
        {
            await GetRequiredService<IRepository<SupplierIngredient, Guid>>()
                .HardDeleteAsync(x => x.Id == seed.PriceId);
            await GetRequiredService<IRepository<Supplier, Guid>>()
                .HardDeleteAsync(x => x.Id == seed.SupplierId);
        });

        (await ApplyAsync(content)).IsSuccess.ShouldBeTrue();

        await WithUnitOfWorkAsync(async () =>
        {
            (await GetRequiredService<IRepository<Supplier, Guid>>().FindAsync(seed.SupplierId))
                .ShouldNotBeNull();
            (await GetRequiredService<IRepository<SupplierIngredient, Guid>>().FindAsync(seed.PriceId))!
                .UnitPrice.ShouldBe(12m);
        });
    }

    [Fact]
    public async Task Supplier_Deleted_In_Cloud_Should_Be_Deleted_On_Box()
    {
        var seed = await SeedPurchasingAsync("REST344-DEL", withOrder: false);
        await WithUnitOfWorkAsync(() =>
            GetRequiredService<IRepository<Supplier, Guid>>().DeleteAsync(seed.SupplierId, autoSave: true));
        var content = await ExportAsync(includePurchasing: true);

        // Kutunun hâli: tedarikçi henüz silinmemiş.
        await WithUnitOfWorkAsync(async () =>
        {
            using (GetRequiredService<IDataFilter>().Disable<ISoftDelete>())
            {
                var suppliers = GetRequiredService<IRepository<Supplier, Guid>>();
                var supplier = await suppliers.GetAsync(seed.SupplierId);
                supplier.IsDeleted = false;
                await suppliers.UpdateAsync(supplier, autoSave: true);
            }
        });
        (await InUowAsync(() =>
            GetRequiredService<IRepository<Supplier, Guid>>().FindAsync(seed.SupplierId))).ShouldNotBeNull();

        (await ApplyAsync(content)).IsSuccess.ShouldBeTrue();

        (await InUowAsync(() =>
            GetRequiredService<IRepository<Supplier, Guid>>().FindAsync(seed.SupplierId))).ShouldBeNull();
    }

    private sealed record PurchasingSeed(Guid DefinitionId, Guid SupplierId, Guid PriceId, Guid OrderId);

    private async Task<PurchasingSeed> SeedPurchasingAsync(string code, bool withOrder = true)
    {
        var definition = new IngredientDefinition(Guid.NewGuid(), $"Tanım {code}", code, UnitOfMeasure.Kilogram);
        var supplier = new Supplier(
            Guid.NewGuid(), $"Tedarikçi {code}", (1000000000L + Math.Abs(code.GetHashCode() % 99999999)).ToString(), code);
        var price = new SupplierIngredient(
            Guid.NewGuid(), supplier.Id, definition.Id, 12m, 1m, "TRY", "kg", new DateTime(2026, 1, 1));
        var order = new PurchaseOrder(Guid.NewGuid(), SyncTestData.BranchId, supplier.Id, code, DateTime.UtcNow, "TRY");
        order.AddLine(definition.Id, 5m, "kg", 10m, 1m);
        order.AddLine(definition.Id, 3m, "kg", 20m, 1m);
        order.SubmitForApproval();
        order.Approve(Guid.NewGuid(), DateTime.UtcNow);
        order.MarkAsSent();

        await WithUnitOfWorkAsync(async () =>
            await GetRequiredService<IRepository<IngredientDefinition, Guid>>().InsertAsync(definition, autoSave: true));
        await WithUnitOfWorkAsync(async () =>
        {
            await GetRequiredService<IRepository<Supplier, Guid>>().InsertAsync(supplier, autoSave: true);
            await GetRequiredService<IRepository<SupplierIngredient, Guid>>().InsertAsync(price, autoSave: true);
        });

        if (withOrder)
        {
            // Satınalma siparişi, transfer ve mal kabul kutudan olay olarak akar; buluttaki hazırlık olay yazmaz.
            using (AsCloudWrite())
            await WithUnitOfWorkAsync(async () =>
                await GetRequiredService<IRepository<PurchaseOrder, Guid>>().InsertAsync(order, autoSave: true));
        }

        return new PurchasingSeed(definition.Id, supplier.Id, price.Id, order.Id);
    }

    private async Task<T> InUowAsync<T>(Func<Task<T>> func)
    {
        T result = default!;
        await WithUnitOfWorkAsync(async () => result = await func());
        return result;
    }

    private async Task<DefinitionSyncResult> ApplyAsync(DefinitionSnapshotContentDto content)
    {
        var bytes = DefinitionSnapshotSerializer.Serialize(content);
        var version = DateTime.UtcNow;
        _client.Enqueue(Batch(version, DefinitionSnapshotSerializer.ComputeHash(bytes), 0, 1, bytes));
        return await _service.RunOnceAsync();
    }

    private Task<PurchaseOrder?> FindOrderAsync(Guid id) => InUowAsync(async () =>
    {
        using (GetRequiredService<IDataFilter>().Disable<IMultiOrganizationUnit>())
        {
            return await GetRequiredService<IRepository<PurchaseOrder, Guid>>().FindAsync(id, includeDetails: true);
        }
    });

    private async Task<int[]> ReadLineIdsAsync(Guid orderId) =>
        (await FindOrderAsync(orderId))!.Lines.Select(x => x.Id).OrderBy(x => x).ToArray();

    /// <summary>
    /// Kutunun siparişe yazdığı değişikliği taklit eder. Test kanalın uygulamasını sınar; kutudaki olay
    /// yakalaması şube bağlamı ister ve burada sınanmaz.
    /// </summary>
    private Task UpdateOrderAsync(Guid id, Action<PurchaseOrder> change) => WithUnitOfWorkAsync(async () =>
    {
        using (AsCloudWrite())
        using (GetRequiredService<IDataFilter>().Disable<IMultiOrganizationUnit>())
        {
            var orders = GetRequiredService<IRepository<PurchaseOrder, Guid>>();
            var order = await orders.GetAsync(id, includeDetails: true);
            change(order);
            await orders.UpdateAsync(order, autoSave: true);
        }
    });

    private async Task<DefinitionSnapshotContentDto> ExportAsync(bool includePurchasing = false)
    {
        var result = new DefinitionSnapshotContentDto();
        var channelSections = GetRequiredService<DefinitionChannelSections>();
        await WithUnitOfWorkAsync(async () =>
        {
            var context = new BootstrapExportContext(
                Guid.NewGuid(), Guid.NewGuid(), null, SyncTestData.BranchId, DateTime.UtcNow, null);
            var names = includePurchasing
                ? new[]
                {
                    DefinitionSyncConsts.IngredientsSection,
                    DefinitionSyncConsts.RecipesSection,
                    DefinitionSyncConsts.SuppliersSection,
                    DefinitionSyncConsts.PurchaseOrdersSection
                }
                // Eski bulut sürümünün içeriği: satınalma bölümleri yok.
                : new[]
                {
                    DefinitionSyncConsts.IngredientsSection,
                    DefinitionSyncConsts.RecipesSection
                };
            foreach (var name in names)
            {
                var section = await (channelSections.Find(name) ?? _definitions.Find(name))!.ExportAsync(context);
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
