using Microsoft.EntityFrameworkCore;
using Restaurant.Inventory.Entities;
using Restaurant.Inventory.EntityFrameworkCore;
using Restaurant.Order.EntityFrameworkCore;
using Restaurant.Products.Entities;
using Restaurant.Products.EntityFrameworkCore;
using Restaurant.Recipes;
using Restaurant.Recipes.EntityFrameworkCore;
using Restaurant.Devices.Entities;
using Restaurant.Devices.EntityFrameworkCore;
using Restaurant.Sync.Entities;
using Restaurant.Sync.EntityFrameworkCore;
using Restaurant.Shared.Entities;
using Restaurant.Shared.EntityFrameworkCore;
using Restaurant.Shared.MultiTenancy;
using Restaurant.Shared.Onboarding;
using Volo.Abp.AuditLogging.EntityFrameworkCore;
using Volo.Abp.BackgroundJobs.EntityFrameworkCore;
using Volo.Abp.BlobStoring.Database.EntityFrameworkCore;
using Volo.Abp.DependencyInjection;
using Volo.Abp.FeatureManagement.EntityFrameworkCore;
using Volo.Abp.Identity.EntityFrameworkCore;
using Volo.Abp.OpenIddict.EntityFrameworkCore;
using Volo.Abp.PermissionManagement.EntityFrameworkCore;
using Volo.Abp.SettingManagement.EntityFrameworkCore;
using Volo.Abp.TenantManagement.EntityFrameworkCore;
using OrderEntity = Restaurant.Order.Entities.Order;
using OrderOwnershipTransfer = Restaurant.Order.Entities.OrderOwnershipTransfer;
using OrderSequenceEntity = Restaurant.Order.Entities.OrderSequence;
using OrderTableEntity = Restaurant.Order.Entities.Table;

namespace Restaurant.Persistence.Data;

[ReplaceDbContext(
    typeof(IInventoryDbContext),
    typeof(IRecipeDbContext),
    typeof(IProductDbContext),
    typeof(ISharedDbContext),
    typeof(IDevicesDbContext),
    typeof(ISyncDbContext),
    typeof(IOrderDbContext))]
public class WebDbContext : OrganizationUnitFilteredDbContext<WebDbContext>,
    IInventoryDbContext,
    IRecipeDbContext,
    IProductDbContext,
    ISharedDbContext,
    IDevicesDbContext,
    ISyncDbContext,
    IOrderDbContext
{

    public const string DbTablePrefix = "App";
    public const string DbSchema = null;

    // Define a DbSet for each entity of the application
    public DbSet<IngredientDefinition> IngredientDefinitions { get; set; }
    public DbSet<Ingredient> Ingredients { get; set; }
    public DbSet<StockTransaction> StockTransactions { get; set; }

    public DbSet<Recipe> Recipes { get; set; }

    public DbSet<RecipeVersion> RecipeVersions { get; set; }

    public DbSet<Product> Products { get; set; }
    public DbSet<ProductVariant> ProductVariants { get; set; }
    public DbSet<ProductOrganizationUnit> ProductOrganizationUnits { get; set; }

    public DbSet<ProductCostSnapshot> ProductCostSnapshots { get; set; }
    public DbSet<ProductVariantPrice> ProductVariantPrices { get; set; }
    public DbSet<ProductBarcode> ProductBarcodes { get; set; }
    public DbSet<ProductCategory> ProductCategories { get; set; }
    public DbSet<ModifierGroup> ModifierGroups { get; set; }
    public DbSet<ModifierOption> ModifierOptions { get; set; }
    public DbSet<ModifierOptionOrganizationUnit> ModifierOptionOrganizationUnits { get; set; }
    public DbSet<ProductModifierGroupAssignment> ProductModifierGroupAssignments { get; set; }
    public DbSet<ProductComponent> ProductComponents { get; set; }
    public DbSet<Menu> Menus { get; set; }
    public DbSet<MenuItem> MenuItems { get; set; }
    public DbSet<Campaign> Campaigns { get; set; }
    public DbSet<Department> Departments { get; set; }
    public DbSet<Supplier> Suppliers { get; set; }
    public DbSet<SupplierIngredient> SupplierIngredients { get; set; }
    public DbSet<PurchaseOrder> PurchaseOrders { get; set; }

    public DbSet<GoodsReceipt> GoodsReceipts { get; set; }
    public DbSet<SupplierReturn> SupplierReturns { get; set; }
    public DbSet<StockCount> StockCounts { get; set; }
    public DbSet<StockTransfer> StockTransfers { get; set; }
    public DbSet<ProductionOrder> ProductionOrders { get; set; }
    public DbSet<StockBatch> StockBatches { get; set; }
    public DbSet<IngredientCostHistory> IngredientCostHistories { get; set; }

    /// <summary>REST-327 açık sipariş satırlarının dondurulmuş tüketim planları.</summary>
    public DbSet<OrderLineConsumptionPlan> OrderLineConsumptionPlans { get; set; }

    public DbSet<OrderEntity> Orders { get; set; }
    public DbSet<OrderOwnershipTransfer> OrderOwnershipTransfers { get; set; }
    public DbSet<OrderSequenceEntity> OrderSequences { get; set; }
    public DbSet<OrderTableEntity> Tables { get; set; }

    public DbSet<BranchOperationState> BranchOperationStates { get; set; }
    public DbSet<BusinessDay> BusinessDays { get; set; }
    public DbSet<BranchDaySettings> BranchDaySettings { get; set; }
    public DbSet<CashSession> CashSessions { get; set; }
    public DbSet<CashMovement> CashMovements { get; set; }
    public DbSet<DayEndReport> DayEndReports { get; set; }

    public DbSet<UserPin> UserPins { get; set; }
    public DbSet<UserSessionLock> UserSessionLocks { get; set; }
    public DbSet<DeviceCommand> DeviceCommands { get; set; }
    public DbSet<BranchBox> BranchBoxes { get; set; }
    public DbSet<BranchBoxEnrollmentToken> BranchBoxEnrollmentTokens { get; set; }
    public DbSet<BranchBoxLifecycleAuditLog> BranchBoxLifecycleAuditLogs { get; set; }
    public DbSet<BranchBoxChannelHealth> BranchBoxChannelHealths { get; set; }
    public DbSet<BranchBoxChannelHealthHistory> BranchBoxChannelHealthHistories { get; set; }
    public DbSet<BranchBoxRelease> BranchBoxReleases { get; set; }
    public DbSet<BranchBoxRolloutPlan> BranchBoxRolloutPlans { get; set; }
    public DbSet<BranchBoxDesiredState> BranchBoxDesiredStates { get; set; }
    public DbSet<BranchBoxRolloutAuditLog> BranchBoxRolloutAuditLogs { get; set; }
    public DbSet<BranchBoxLanCertificate> BranchBoxLanCertificates { get; set; }
    public DbSet<HardwareTerminal> HardwareTerminals { get; set; }
    public DbSet<Device> Devices { get; set; }
    public DbSet<BranchSecuritySettings> BranchSecuritySettings { get; set; }
    public DbSet<SessionLockAuditLog> SessionLockAuditLogs { get; set; }

    /// <summary>
    /// bkz. REST-297 - kutuda yapılan giriş denemeleri. Kayıt kutuda oluşur; buluta taşınması
    /// komut replay altyapısına bağlı (REST-298/299).
    /// </summary>
    public DbSet<BranchBoxLoginAuditLog> BranchBoxLoginAuditLogs { get; set; }
    public DbSet<UserSecurityAuditLog> UserSecurityAuditLogs { get; set; }

    public DbSet<TenantDomain> TenantDomains { get; set; }
    public DbSet<TenantProfile> TenantProfiles { get; set; }

    /// <summary>
    /// bkz. REST-296 - kutunun katalog senkron durumu. Tablo ortak şemada durur ama BULUT
    /// veritabanında boş kalır; senkron durumu kutunun kendi bilgisidir.
    /// </summary>
    public DbSet<CatalogSyncState> CatalogSyncStates { get; set; }

    /// <summary>
    /// bkz. REST-297 - kutunun kimlik senkron durumu. Katalogla aynı gerekçe: tablo ortak şemada,
    /// veri yalnız kutuda.
    /// </summary>
    public DbSet<IdentitySyncState> IdentitySyncStates { get; set; }

    /// <summary>bkz. REST-326 - yapılandırma kanalının kutu tarafı durumu; bulutta boş kalır.</summary>
    public DbSet<ConfigurationSyncState> ConfigurationSyncStates { get; set; }

    /// <summary>bkz. REST-327 - reçete/tanım kanalının kutu tarafı durumu.</summary>
    public DbSet<DefinitionSyncState> DefinitionSyncStates { get; set; }

    /// <summary>Şube satış mutasyonlarının atomik komut outbox'ı; bulut veritabanında boş kalır.</summary>
    public DbSet<SyncCommand> SyncCommands { get; set; }
    public DbSet<SyncCommandInbox> SyncCommandInboxes { get; set; }
    public DbSet<BranchCommand> BranchCommands { get; set; }
    public DbSet<BranchCommandInbox> BranchCommandInboxes { get; set; }
    public DbSet<SyncChangeOutbox> SyncChangeOutboxes { get; set; }
    public DbSet<SyncChangeFeedStream> SyncChangeFeedStreams { get; set; }
    public DbSet<SyncChangeFeedEntry> SyncChangeFeedEntries { get; set; }
    public DbSet<SyncChangeFeedCheckpoint> SyncChangeFeedCheckpoints { get; set; }
    public DbSet<SyncChangeFeedInbox> SyncChangeFeedInboxes { get; set; }
    public DbSet<SyncException> SyncExceptions { get; set; }

    /// <summary>bkz. REST-319 - üretilmiş başlangıç paketlerinin manifestleri.</summary>
    public DbSet<BranchBootstrapPackage> BranchBootstrapPackages { get; set; }
    public DbSet<BranchBoxCutoverAuthorization> BranchBoxCutoverAuthorizations { get; set; }

    /// <summary>bkz. REST-319 - kutunun paket uygulama koşuları; bulut veritabanında boş kalır.</summary>
    public DbSet<BootstrapRun> BootstrapRuns { get; set; }

    public WebDbContext(DbContextOptions<WebDbContext> options)
        : base(options)
    {
    }

    protected override void OnModelCreating(ModelBuilder builder)
    {
        base.OnModelCreating(builder);

        builder.ConfigureInventory();
        builder.ConfigureRecipe();
        builder.ConfigureProduct();
        builder.ConfigureShared();
        builder.ConfigureDevices();
        builder.ConfigureSync();
        builder.ConfigureOrder();

        /* Include modules to your migration db context */

        builder.ConfigureSettingManagement();
        builder.ConfigureBackgroundJobs();
        builder.ConfigureAuditLogging();
        builder.ConfigureFeatureManagement();
        builder.ConfigurePermissionManagement();
        builder.ConfigureBlobStoring();
        builder.ConfigureIdentity();
        builder.ConfigureOpenIddict();
        builder.ConfigureTenantManagement();

        /* Configure your own entities here */
    }
}

