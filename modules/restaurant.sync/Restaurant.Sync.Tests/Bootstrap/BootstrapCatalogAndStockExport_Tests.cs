using Restaurant.Inventory.Entities;
using Restaurant.Recipes;
using Restaurant.Sync.Bootstrap;
using Restaurant.Sync.Bootstrap.Payloads;
using Shouldly;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Threading.Tasks;
using Volo.Abp.Domain.Repositories;
using Volo.Abp.Guids;
using Xunit;

namespace Restaurant.Sync.Tests.Bootstrap;

/// <summary>
/// Paket bölümlerinin kapsam testleri: reçete uygulanabilirliği, owned şube
/// listesinin daraltılması, iki şubeli belgeler ve FK kapanışı.
///
/// <para>
/// Uygulanabilirlik kuralı domain'le (<c>IsTenantWide</c>) aynı: şube listesi boşsa tüm
/// şubeler, doluysa bu şube listede olmalı. Liste kutuya yalnız bu şubeyle gider —
/// daraltılmasaydı komşu şubelerin kimlikleri pakete sızardı.
/// </para>
/// </summary>
public class BootstrapCatalogAndStockExport_Tests : SyncIntegrationTestBase
{
    private readonly BootstrapExportDefinitions _definitions;
    private readonly IGuidGenerator _guidGenerator;

    private readonly Guid _mine = Guid.NewGuid();
    private readonly Guid _neighbour = Guid.NewGuid();

    public BootstrapCatalogAndStockExport_Tests()
    {
        _definitions = GetRequiredService<BootstrapExportDefinitions>();
        _guidGenerator = GetRequiredService<IGuidGenerator>();
    }

    /* ========================================
     * UYGULANABİLİRLİK ve DARALTMA
     * ======================================== */

    [Fact]
    public async Task Recipes_should_follow_branch_applicability_and_carry_only_this_branch()
    {
        var tenantWide = new Recipe(_guidGenerator.Create(), null, name: "Tüm şubeler");
        var shared = new Recipe(_guidGenerator.Create(), null, name: "Bu ve komşu", organizationUnitIds: new[] { _mine, _neighbour });
        var neighbourOnly = new Recipe(_guidGenerator.Create(), null, name: "Yalnız komşu", organizationUnitIds: new[] { _neighbour });

        await WithUnitOfWorkAsync(async () =>
        {
            var recipes = GetRequiredService<IRepository<Recipe, Guid>>();
            await recipes.InsertAsync(tenantWide, autoSave: true);
            await recipes.InsertAsync(shared, autoSave: true);
            await recipes.InsertAsync(neighbourOnly, autoSave: true);
        });

        var payload = await ExportAsync("Recipes");
        var rows = RowsOf<Recipe>(payload);

        rows.Select(IdOf).ShouldBe(new[] { tenantWide.Id, shared.Id }, ignoreOrder: true);
        OrganizationUnitsOf(rows.Single(r => IdOf(r) == shared.Id)).ShouldBe(new[] { _mine });
        Encoding.UTF8.GetString(payload.Content).ShouldNotContain(_neighbour.ToString());
    }

    /* ========================================
     * İKİ ŞUBELİ BELGE
     * ======================================== */

    /// <summary>
    /// Transferde global şube filtresi YOK. Bu şubenin taraf olduğu belge girer (karşı şubenin
    /// kimliği kaçınılmaz olarak taşınır); iki başka şube arasındaki belge GİRMEZ.
    /// </summary>
    [Fact]
    public async Task Stock_transfers_should_carry_only_documents_this_branch_is_party_to()
    {
        var outgoing = new StockTransfer(_guidGenerator.Create(), _mine, _neighbour, "TR-OUT");
        var foreign = new StockTransfer(_guidGenerator.Create(), _neighbour, Guid.NewGuid(), "TR-FOREIGN");

        // Satınalma siparişi, transfer ve mal kabul kutudan olay olarak akar; buluttaki hazırlık olay yazmaz.
        using (AsCloudWrite())
        await WithUnitOfWorkAsync(async () =>
        {
            var transfers = GetRequiredService<IRepository<StockTransfer, Guid>>();
            await transfers.InsertAsync(outgoing, autoSave: true);
            await transfers.InsertAsync(foreign, autoSave: true);
        });

        var rows = RowsOf<StockTransfer>(await ExportAsync("StockTransfers"));

        rows.Select(IdOf).ShouldBe(new[] { outgoing.Id });
    }

    /* ========================================
     * FK KAPANIŞI
     * ======================================== */

    /// <summary>
    /// GoodsReceipt -> PurchaseOrder gerçek FK. Pencere içindeki mal kabulün gösterdiği sipariş
    /// pencere DIŞINDA kalsa bile pakete girer; kimsenin göstermediği eski sipariş girmez.
    /// </summary>
    [Fact]
    public async Task Old_purchase_order_referenced_by_a_recent_receipt_must_travel()
    {
        var supplier = new Supplier(_guidGenerator.Create(), "Tedarikçi", "1111111111", "SUP-1");
        var referencedOld = new PurchaseOrder(_guidGenerator.Create(), _mine, supplier.Id, "PO-OLD-REF", DateTime.UtcNow, "TRY");
        var unreferencedOld = new PurchaseOrder(_guidGenerator.Create(), _mine, supplier.Id, "PO-OLD", DateTime.UtcNow, "TRY");
        var receipt = new GoodsReceipt(_guidGenerator.Create(), referencedOld.Id, _mine, DateTime.UtcNow, "GR-1");

        // Satınalma siparişi, transfer ve mal kabul kutudan olay olarak akar; buluttaki hazırlık olay yazmaz.
        using (AsCloudWrite())
        await WithUnitOfWorkAsync(async () =>
        {
            await GetRequiredService<IRepository<Supplier, Guid>>().InsertAsync(supplier, autoSave: true);
            var orders = GetRequiredService<IRepository<PurchaseOrder, Guid>>();
            await orders.InsertAsync(referencedOld, autoSave: true);
            await orders.InsertAsync(unreferencedOld, autoSave: true);
            await GetRequiredService<IRepository<GoodsReceipt, Guid>>().InsertAsync(receipt, autoSave: true);
        });

        // İki siparişi pencerenin DIŞINA it: oluşturulma zamanı iki yıl önce.
        using (AsCloudWrite())
        await WithUnitOfWorkAsync(async () =>
        {
            var db = await BootstrapDbContextResolver.GetDbContextAsync(ServiceProvider, typeof(PurchaseOrder));
            foreach (var id in new[] { referencedOld.Id, unreferencedOld.Id })
            {
                var entity = await db.FindAsync<PurchaseOrder>(id);
                db.Entry(entity!).Property(nameof(PurchaseOrder.CreationTime)).CurrentValue = DateTime.UtcNow.AddYears(-2);
            }

            await db.SaveChangesAsync();
        });

        var rows = RowsOf<PurchaseOrder>(await ExportAsync("PurchaseOrders", cutoff: DateTime.UtcNow.AddMonths(-12)));

        rows.Select(IdOf).ShouldBe(new[] { referencedOld.Id });
    }

    /// <summary>
    /// Ingredient.PreferredSupplierId -> Supplier gerçek FK ve kapsam matrisinin ilk hâlinde
    /// atlanmıştı. Bu şubenin hammaddesinin tercih ettiği tedarikçi pakete girmeli; kimsenin
    /// göstermediği tedarikçi girmemeli.
    /// </summary>
    [Fact]
    public async Task Preferred_supplier_of_a_branch_ingredient_must_travel()
    {
        var preferred = new Supplier(_guidGenerator.Create(), "Tercih edilen", "2222222222", "SUP-PREF");
        var unrelated = new Supplier(_guidGenerator.Create(), "İlgisiz", "3333333333", "SUP-NONE");
        var definition = new IngredientDefinition(_guidGenerator.Create(), "Un", "UN-1", UnitOfMeasure.Kilogram);
        var ingredient = new Ingredient(_guidGenerator.Create(), definition.Id, unitCost: 10m) { OrganizationUnitId = _mine };
        ingredient.SetPreferredSupplier(preferred.Id);

        await WithUnitOfWorkAsync(async () =>
        {
            var suppliers = GetRequiredService<IRepository<Supplier, Guid>>();
            await suppliers.InsertAsync(preferred, autoSave: true);
            await suppliers.InsertAsync(unrelated, autoSave: true);
            await GetRequiredService<IRepository<IngredientDefinition, Guid>>().InsertAsync(definition, autoSave: true);
            await GetRequiredService<IRepository<Ingredient, Guid>>().InsertAsync(ingredient, autoSave: true);
        });

        var rows = RowsOf<Supplier>(await ExportAsync("Suppliers"));

        rows.Select(IdOf).ShouldBe(new[] { preferred.Id });
    }

    /* ========================================
     * YARDIMCILAR
     * ======================================== */

    private async Task<BootstrapSectionPayload> ExportAsync(string section, DateTime? cutoff = null)
    {
        BootstrapSectionPayload payload = null!;

        await WithUnitOfWorkAsync(async () =>
            payload = await _definitions.Find(section)!.ExportAsync(
                new BootstrapExportContext(Guid.NewGuid(), Guid.NewGuid(), null, _mine, DateTime.UtcNow, cutoff)));

        return payload;
    }

    private static List<BootstrapRow> RowsOf<T>(BootstrapSectionPayload payload) =>
        JsonSerializer.Deserialize<BootstrapSectionContent>(payload.Content, BootstrapJson.Options)!
            .Entities[typeof(T).FullName!];

    private static Guid IdOf(BootstrapRow row) => row.Values["Id"].GetGuid();

    private static IEnumerable<Guid> OrganizationUnitsOf(BootstrapRow row) =>
        row.Owned["OrganizationUnits"].Select(u => u.Values["OrganizationUnitId"].GetGuid());
}
