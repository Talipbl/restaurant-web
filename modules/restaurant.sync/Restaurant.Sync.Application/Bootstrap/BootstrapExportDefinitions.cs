using Microsoft.EntityFrameworkCore;
using Restaurant.Devices.Entities;
using Restaurant.Inventory.Entities;
using Restaurant.Order.Entities;
using Restaurant.Products.Entities;
using Restaurant.Shared.Entities;
using Restaurant.Shared.Onboarding;
using System;
using System.Collections.Generic;
using System.Linq;
using Volo.Abp.Auditing;
using Volo.Abp.Data;
using Volo.Abp.DependencyInjection;
using Volo.Abp.FeatureManagement;
using Volo.Abp.SettingManagement;
using Volo.Abp.TenantManagement;

namespace Restaurant.Sync.Bootstrap;

/// <summary>
/// bkz. REST-319 - bölüm tanımlarının kataloğu: bölüm adı → entity kümeleri ve kapsam filtreleri.
///
/// <para>
/// <b>Filtreler kapsamın kendisidir.</b> Üretim sırasında global filtreler kapalıdır; burada
/// yazılmayan şube/kiracı koşulu uygulanmaz. Her kümede şube ve kiracı AÇIKÇA yazılır —
/// <c>TenantAndOu</c> tipler dâhil.
/// </para>
///
/// <para>
/// <b>Yarım bölüm yoktur.</b> Bir bölüm ya registry'deki bütün kök tipleriyle tanımlanır ya hiç
/// tanımlanmaz (<c>BootstrapExportDefinitions_Tests</c> zorlar). Tanımı olmayan zorunlu bölüm
/// manifestte eksik kalır ve Ready kapısı onu reddeder; yarım tanımlı bir bölüm ise manifestte
/// "tamam" görünür ve bu tespit edilemezdi.
/// </para>
///
/// <para>
/// <b>"Yalnız kapanmış" filtresi yazılmadı.</b> Cutover önkoşulu açık sipariş, kasa ve gün
/// olmadığını sunucuda garanti ediyor (<see cref="BootstrapCutoverPreconditionChecker"/>); aynı
/// kuralı burada tekrarlamak iki doğruluk kaynağı yaratırdı.
/// </para>
/// </summary>
public class BootstrapExportDefinitions : ITransientDependency
{
    /// <summary>
    /// <c>Settings</c> bölümüne girebilen setting grupları: yalnız bizim modüllerin davranış
    /// anahtarları. Kiracı ayarları arasında sır olabilir (ör. e-posta parolası) — çalınan bir
    /// kutu onları taşımamalı. Yeni bir modül setting grubu eklerse buraya bilinçli olarak eklenir.
    /// </summary>
    public static readonly IReadOnlyList<string> SettingNamePrefixes = new[]
    {
        "Devices.", "Inventory.", "Order.", "Product.", "Recipe.", "Shared."
    };

    /// <summary>ABP'nin kiracı düzeyi setting/feature sağlayıcı adı.</summary>
    private const string TenantProviderName = "T";

    private static readonly IReadOnlyDictionary<string, IBootstrapEntitySet[]> Definitions =
        new Dictionary<string, IBootstrapEntitySet[]>(StringComparer.Ordinal)
        {
            /* ========================================
             * KİRACI BAĞLAMI
             * ======================================== */

            // Yalnız kutunun kendi kiracısının tek satırı. Bağlantı dizeleri ayrı entity'dir ve
            // owned olmadığı için satır serileştiricisi onları taşımaz.
            ["Tenant"] = Sets(new BootstrapEntitySet<Tenant>((q, c) => q.Where(x => x.Id == c.TenantId))),

            ["Settings"] = Sets(new BootstrapEntitySet<Setting>((q, c) => TenantSettings(q, c))),

            ["Features"] = Sets(new BootstrapEntitySet<FeatureValue>((q, c) =>
            {
                var key = c.TenantId?.ToString();
                return q.Where(x => x.ProviderName == TenantProviderName && x.ProviderKey == key);
            })),

            ["TenantProfile"] = Sets(new BootstrapEntitySet<TenantProfile>((q, c) => q.Where(x => x.TenantId == c.TenantId))),

            /* ========================================
             * ŞUBE TANIMLARI
             * ======================================== */

            // Üçünün de PK'sı ŞUBE KİMLİĞİNİN KENDİSİ (OrganizationUnitId => Id) ve hiçbiri
            // IMultiOrganizationUnit değil - şube filtresi Id üzerinden elle yazılıyor.
            ["BranchSettings"] = Sets(
                new BootstrapEntitySet<BranchSecuritySettings>((q, c) => Branch(q.Where(x => x.Id == c.OrganizationUnitId), c)),
                new BootstrapEntitySet<BranchDaySettings>((q, c) => Branch(q.Where(x => x.Id == c.OrganizationUnitId), c)),
                new BootstrapEntitySet<BranchOperationState>((q, c) => Branch(q.Where(x => x.Id == c.OrganizationUnitId), c))),

            ["Terminals"] = Sets(
                new BootstrapEntitySet<HardwareTerminal>((q, c) => Branch(q.Where(x => x.OrganizationUnitId == c.OrganizationUnitId), c)),
                new BootstrapEntitySet<Device>((q, c) => Branch(q.Where(x => x.OrganizationUnitId == c.OrganizationUnitId), c))),

            /* ========================================
             * KATALOG
             * ======================================== */

            // Kurallar katalog delta kanalıyla (CatalogSyncAppService) BİREBİR aynı. İki kanal farklı
            // karar verseydi delta turu bootstrap'ın getirdiğini bozar ya da tersi olurdu.
            //
            // Bilinen risk, iki kanalda da aynı: ProductVariant.DepartmentId -> Department gerçek FK ve
            // departmanlar yalnız bu şubeninkiler taşınıyor. Varyant başka şubenin departmanını
            // gösteriyorsa kutu FK ihlaliyle YÜKSEK SESLE düşer; sessizce null'a çevrilmez.
            ["Catalog"] = Sets(
                new BootstrapEntitySet<ProductCategory>((q, c) => q.Where(x => x.TenantId == c.TenantId)),
                new BootstrapEntitySet<Product>((q, c) => q.Where(x => x.TenantId == c.TenantId)),
                new BootstrapEntitySet<ProductVariant>((q, c) => q.Where(x => x.TenantId == c.TenantId)),
                new BootstrapEntitySet<ProductVariantPrice>((q, c) => Branch(q.Where(x => x.OrganizationUnitId == c.OrganizationUnitId), c)),
                new BootstrapEntitySet<ProductBarcode>((q, c) => q.Where(x => x.TenantId == c.TenantId)),
                new BootstrapEntitySet<ProductOrganizationUnit>((q, c) => Branch(q.Where(x => x.OrganizationUnitId == c.OrganizationUnitId), c)),
                new BootstrapEntitySet<ProductComponent>((q, c) => q.Where(x => x.TenantId == c.TenantId)),
                new BootstrapEntitySet<ModifierGroup>((q, c) => q.Where(x => x.TenantId == c.TenantId)),

                // Owned IngredientDeltas (modifiye -> hammadde etkisi) seçenekle birlikte gider.
                new BootstrapEntitySet<ModifierOption>((q, c) => q.Where(x => x.TenantId == c.TenantId)),
                new BootstrapEntitySet<ModifierOptionOrganizationUnit>((q, c) => Branch(q.Where(x => x.OrganizationUnitId == c.OrganizationUnitId), c)),
                new BootstrapEntitySet<ProductModifierGroupAssignment>((q, c) => q.Where(x => x.TenantId == c.TenantId)),

                // Uygulanabilirlik: şube listesi boşsa tüm şubeler, doluysa bu şube listede olmalı.
                new BootstrapEntitySet<Menu>((q, c) => ApplicableMenus(q, c)).WithRowTransform(NarrowOrganizationUnits),
                new BootstrapEntitySet<MenuItem>((db, q, c) =>
                {
                    var menuIds = ApplicableMenus(db.Set<Menu>(), c).Select(m => m.Id);
                    return q.Where(i => i.TenantId == c.TenantId && menuIds.Contains(i.MenuId));
                }),
                new BootstrapEntitySet<Campaign>((q, c) => q.Where(x => x.TenantId == c.TenantId
                        && (x.OrganizationUnits.Count == 0 || x.OrganizationUnits.Any(o => o.OrganizationUnitId == c.OrganizationUnitId))))
                    .WithRowTransform(NarrowOrganizationUnits),

                new BootstrapEntitySet<Department>((q, c) => Branch(q.Where(x => x.OrganizationUnitId == c.OrganizationUnitId), c)),
                new BootstrapEntitySet<Table>((q, c) => Branch(q.Where(x => x.OrganizationUnitId == c.OrganizationUnitId), c))),

            ["CostSnapshots"] = Sets(new BootstrapEntitySet<ProductCostSnapshot>((q, c) =>
                Since(Branch(q.Where(x => x.OrganizationUnitId == c.OrganizationUnitId), c), c))),

            /* ========================================
             * HAMMADDE ve STOK
             * ======================================== */

            ["Ingredients"] = Sets(new BootstrapEntitySet<IngredientDefinition>((q, c) => q.Where(x => x.TenantId == c.TenantId))),

            // Güncel bakiye OTORİTATİF taşınır; hareketten yeniden hesaplanmaz.
            ["StockBalances"] = Sets(
                new BootstrapEntitySet<Ingredient>((q, c) => Branch(q.Where(x => x.OrganizationUnitId == c.OrganizationUnitId), c)),
                new BootstrapEntitySet<StockBatch>((q, c) => Branch(q.Where(x => x.OrganizationUnitId == c.OrganizationUnitId), c))),

            ["IngredientCosts"] = Sets(new BootstrapEntitySet<IngredientCostHistory>((q, c) =>
                Since(Branch(q.Where(x => x.OrganizationUnitId == c.OrganizationUnitId), c), c))),

            ["StockTransactions"] = Sets(new BootstrapEntitySet<StockTransaction>((q, c) =>
                Since(Branch(q.Where(x => x.OrganizationUnitId == c.OrganizationUnitId), c), c))),

            ["Suppliers"] = Sets(
                new BootstrapEntitySet<Supplier>((db, q, c) =>
                {
                    var supplierIds = ReferencedSupplierIds(db, c);
                    return q.Where(x => x.TenantId == c.TenantId && supplierIds.Contains(x.Id));
                }),
                new BootstrapEntitySet<SupplierIngredient>((db, q, c) =>
                {
                    var supplierIds = ReferencedSupplierIds(db, c);
                    return q.Where(x => x.TenantId == c.TenantId && supplierIds.Contains(x.SupplierId));
                })),

            /* ========================================
             * REÇETE
             * ======================================== */

            // Uygulanabilirlik kuralı Recipe.IsTenantWide / katalog kanalıyla AYNI: şube listesi boşsa
            // tüm şubeler, doluysa bu şube listede olmalı. Liste kutuya yalnız bu şubeyle gider.
            ["Recipes"] = Sets(
                new BootstrapEntitySet<Restaurant.Recipes.Recipe>((q, c) => ApplicableRecipes(q, c))
                    .WithRowTransform(NarrowOrganizationUnits),

                // Tarihsel siparişin hangi reçete sürümüyle üretildiği buna bağlı: uygulanabilir her
                // reçetenin BÜTÜN sürümleri, pencere olmadan.
                new BootstrapEntitySet<Restaurant.Recipes.RecipeVersion>((db, q, c) =>
                {
                    var recipeIds = ApplicableRecipes(db.Set<Restaurant.Recipes.Recipe>(), c).Select(r => r.Id);
                    return q.Where(v => v.TenantId == c.TenantId && recipeIds.Contains(v.RecipeId));
                })),

            /* ========================================
             * STOK BELGELERİ
             * ======================================== */

            // GoodsReceipt -> PurchaseOrder gerçek FK: pencere içindeki mal kabulün gösterdiği
            // sipariş pencere dışında kalsa bile pakete girer (bkz. BranchPurchaseOrders).
            ["PurchaseOrders"] = Sets(new BootstrapEntitySet<PurchaseOrder>((db, q, c) => BranchPurchaseOrders(db, q, c))),

            ["StockDocuments"] = Sets(
                new BootstrapEntitySet<StockCount>((q, c) =>
                    Since(Branch(q.Where(x => x.OrganizationUnitId == c.OrganizationUnitId), c), c)),
                new BootstrapEntitySet<GoodsReceipt>((q, c) => BranchGoodsReceipts(q, c)),
                new BootstrapEntitySet<ProductionOrder>((q, c) =>
                    Since(Branch(q.Where(x => x.OrganizationUnitId == c.OrganizationUnitId), c), c))),

            // Global OU filtresi YOK - belge iki şubeyi ilgilendirir. Yalnız bu şubenin kaynak VEYA
            // hedef olduğu belgeler; karşı şubenin kimliği kaçınılmaz olarak taşınır.
            ["StockTransfers"] = Sets(new BootstrapEntitySet<StockTransfer>((q, c) =>
                Since(Branch(q.Where(x => x.SourceOrganizationUnitId == c.OrganizationUnitId
                                          || x.DestinationOrganizationUnitId == c.OrganizationUnitId), c), c))),

            // SupplierReturn -> GoodsReceipt gerçek FK: iade, mal kabulü pakete girdiyse girer.
            ["SupplierReturns"] = Sets(new BootstrapEntitySet<SupplierReturn>((db, q, c) =>
            {
                var receiptIds = BranchGoodsReceipts(db.Set<GoodsReceipt>(), c).Select(g => g.Id);
                return Branch(q.Where(x => x.OrganizationUnitId == c.OrganizationUnitId
                                           && receiptIds.Contains(x.GoodsReceiptId)), c);
            })),

            /* ========================================
             * GÜN ve KASA
             * ======================================== */

            ["BusinessDays"] = Sets(new BootstrapEntitySet<BusinessDay>((q, c) =>
                Since(Branch(q.Where(x => x.OrganizationUnitId == c.OrganizationUnitId), c), c))),

            ["CashSessions"] = Sets(
                new BootstrapEntitySet<CashSession>((q, c) => BranchCashSessions(q, c)),

                // Hareket, oturumu pakete girdiyse girer: ikisini ayrı ayrı tarihle kesmek
                // oturumu dışarıda kalmış bir hareketi kutuya FK ihlaliyle götürürdü.
                new BootstrapEntitySet<CashMovement>((db, q, c) =>
                {
                    var sessionIds = BranchCashSessions(db.Set<CashSession>(), c).Select(s => s.Id);

                    return q.Where(m => m.OrganizationUnitId == c.OrganizationUnitId
                                        && m.TenantId == c.TenantId
                                        && sessionIds.Contains(m.CashSessionId));
                })),

            ["DayEndReports"] = Sets(new BootstrapEntitySet<DayEndReport>((q, c) =>
                Since(Branch(q.Where(x => x.OrganizationUnitId == c.OrganizationUnitId), c), c))),

            /* ========================================
             * SİPARİŞ NUMARASI
             * ======================================== */

            // Global filtre YOK - OrderSequence ne IMultiTenant ne IMultiOrganizationUnit.
            // Pencerelenmez: sayaç değeriyle gitmezse kutu numarayı sıfırdan üretip çakışır.
            ["OrderSequences"] = Sets(new BootstrapEntitySet<OrderSequence>((q, c) =>
                q.Where(x => x.OrganizationUnitId == c.OrganizationUnitId))),

            /* ========================================
             * SİPARİŞLER (K2)
             * ======================================== */

            // Satırlar ve seçili modifiyeler owned: kökle birlikte serileşir, satırın int kimliği
            // KORUNUR (kutuda IDENTITY_INSERT; bkz. BootstrapIdentityInsert). Ödeme ve sahiplik
            // geçmişi ayrı tablolar ve ikisi de Order'a gerçek FK: yalnız pakete giren siparişlerinki
            // gider — ayrı tarihle kesilselerdi, siparişi pencere dışında kalan bir ödeme kutuda FK
            // ihlali üretirdi (kasa hareketiyle aynı kural).
            ["Orders"] = Sets(
                new BootstrapEntitySet<Order.Entities.Order>((q, c) => BranchOrders(q, c)),
                new BootstrapEntitySet<Payment>((db, q, c) =>
                {
                    var orderIds = BranchOrders(db.Set<Order.Entities.Order>(), c).Select(o => o.Id);
                    return Branch(q.Where(p => orderIds.Contains(p.OrderId)), c);
                }),
                new BootstrapEntitySet<OrderOwnershipTransfer>((db, q, c) =>
                {
                    var orderIds = BranchOrders(db.Set<Order.Entities.Order>(), c).Select(o => o.Id);
                    return Branch(q.Where(t => t.OrganizationUnitId == c.OrganizationUnitId
                                               && orderIds.Contains(t.OrderId)), c);
                }))
        };

    private readonly IServiceProvider _serviceProvider;
    private readonly IDataFilter _dataFilter;

    public BootstrapExportDefinitions(IServiceProvider serviceProvider, IDataFilter dataFilter)
    {
        _serviceProvider = serviceProvider;
        _dataFilter = dataFilter;
    }

    public IReadOnlyCollection<string> SectionNames => Definitions.Keys.ToList();

    public IEnumerable<Type> TypesOf(string sectionName) =>
        Definitions.TryGetValue(sectionName, out var sets) ? sets.Select(x => x.EntityType) : Enumerable.Empty<Type>();

    /// <summary>Bölümün exporter'ı; tanım yoksa <c>null</c> (motor loglayıp atlar, Ready kapısı reddeder).</summary>
    public IBootstrapSectionExporter? Find(string sectionName) =>
        Definitions.TryGetValue(sectionName, out var sets)
            ? new DefinitionSectionExporter(sectionName, sets, _serviceProvider, _dataFilter)
            : null;

    /* ========================================
     * FİLTRE YARDIMCILARI
     * ======================================== */

    private static IBootstrapEntitySet[] Sets(params IBootstrapEntitySet[] sets) => sets;

    private static IQueryable<T> Branch<T>(IQueryable<T> query, BootstrapExportContext context)
        where T : Volo.Abp.MultiTenancy.IMultiTenant
        => query.Where(x => x.TenantId == context.TenantId);

    /// <summary>bkz. REST-319 K6 - operasyonel geçmiş penceresi; kesme yoksa (tam bölüm) filtre yok.</summary>
    private static IQueryable<T> Since<T>(IQueryable<T> query, BootstrapExportContext context)
        where T : IHasCreationTime
    {
        var cutoff = context.HistoryCutoffUtc;

        return cutoff == null ? query : query.Where(x => x.CreationTime >= cutoff.Value);
    }

    private static IQueryable<CashSession> BranchCashSessions(IQueryable<CashSession> query, BootstrapExportContext context)
        => Since(Branch(query.Where(x => x.OrganizationUnitId == context.OrganizationUnitId), context), context);

    private static IQueryable<Order.Entities.Order> BranchOrders(IQueryable<Order.Entities.Order> query, BootstrapExportContext context)
        => Since(Branch(query.Where(x => x.OrganizationUnitId == context.OrganizationUnitId), context), context);

    private static IQueryable<GoodsReceipt> BranchGoodsReceipts(IQueryable<GoodsReceipt> query, BootstrapExportContext context)
        => Since(Branch(query.Where(x => x.OrganizationUnitId == context.OrganizationUnitId), context), context);

    private static IQueryable<PurchaseOrder> BranchPurchaseOrders(
        Microsoft.EntityFrameworkCore.DbContext db, IQueryable<PurchaseOrder> query, BootstrapExportContext context)
    {
        var branchOrders = Branch(query.Where(x => x.OrganizationUnitId == context.OrganizationUnitId), context);
        var cutoff = context.HistoryCutoffUtc;

        if (cutoff == null)
        {
            return branchOrders;
        }

        var referencedByReceipts = BranchGoodsReceipts(db.Set<GoodsReceipt>(), context).Select(g => g.PurchaseOrderId);

        return branchOrders.Where(x => x.CreationTime >= cutoff.Value || referencedByReceipts.Contains(x.Id));
    }

    /// <summary>
    /// Pakete giren belgelerin ve hammaddelerin gösterdiği tedarikçiler. Üçü de gerçek FK:
    /// PurchaseOrder.SupplierId, SupplierReturn.SupplierId, Ingredient.PreferredSupplierId.
    /// </summary>
    private static IQueryable<Guid> ReferencedSupplierIds(Microsoft.EntityFrameworkCore.DbContext db, BootstrapExportContext context)
    {
        var fromOrders = BranchPurchaseOrders(db, db.Set<PurchaseOrder>(), context).Select(x => x.SupplierId);

        var receiptIds = BranchGoodsReceipts(db.Set<GoodsReceipt>(), context).Select(g => g.Id);
        var fromReturns = db.Set<SupplierReturn>()
            .Where(x => x.OrganizationUnitId == context.OrganizationUnitId
                        && x.TenantId == context.TenantId
                        && receiptIds.Contains(x.GoodsReceiptId))
            .Select(x => x.SupplierId);

        var fromIngredients = db.Set<Ingredient>()
            .Where(x => x.OrganizationUnitId == context.OrganizationUnitId
                        && x.TenantId == context.TenantId
                        && x.PreferredSupplierId != null)
            .Select(x => x.PreferredSupplierId!.Value);

        return fromOrders.Union(fromReturns).Union(fromIngredients);
    }

    private static IQueryable<Menu> ApplicableMenus(IQueryable<Menu> query, BootstrapExportContext context)
        => query.Where(m => m.TenantId == context.TenantId
                            && (m.OrganizationUnits.Count == 0
                                || m.OrganizationUnits.Any(o => o.OrganizationUnitId == context.OrganizationUnitId)));

    private static IQueryable<Restaurant.Recipes.Recipe> ApplicableRecipes(
        IQueryable<Restaurant.Recipes.Recipe> query, BootstrapExportContext context)
        => query.Where(r => r.TenantId == context.TenantId
                            && (!r.OrganizationUnits.Any()
                                || r.OrganizationUnits.Any(o => o.OrganizationUnitId == context.OrganizationUnitId)));

    /// <summary>
    /// Owned <c>OrganizationUnits</c> listesini kutunun şubesine daraltır. Tüm şubelerde geçerli
    /// kayıt (boş liste) boş kalır; şubeye özel kayıt yalnız bu şubeyle gider. Daraltılmasaydı
    /// komşu şubelerin kimlikleri pakete sızardı.
    /// </summary>
    private static BootstrapRow NarrowOrganizationUnits(BootstrapRow row, BootstrapExportContext context)
    {
        if (row.Owned.TryGetValue("OrganizationUnits", out var units))
        {
            row.Owned["OrganizationUnits"] = units
                .Where(u => u.Values.TryGetValue("OrganizationUnitId", out var ou) && ou.GetGuid() == context.OrganizationUnitId)
                .ToList();
        }

        return row;
    }

    private static IQueryable<Setting> TenantSettings(IQueryable<Setting> query, BootstrapExportContext context)
    {
        var key = context.TenantId?.ToString();

        return query.Where(x => x.ProviderName == TenantProviderName
                                && x.ProviderKey == key
                                && (x.Name.StartsWith("Devices.")
                                    || x.Name.StartsWith("Inventory.")
                                    || x.Name.StartsWith("Order.")
                                    || x.Name.StartsWith("Product.")
                                    || x.Name.StartsWith("Recipe.")
                                    || x.Name.StartsWith("Shared.")));
    }
}
