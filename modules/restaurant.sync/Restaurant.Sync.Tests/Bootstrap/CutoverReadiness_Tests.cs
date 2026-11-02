using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Localization;
using Restaurant.Devices.Entities;
using Restaurant.Devices.Services;
using Restaurant.Inventory;
using Restaurant.Inventory.Entities;
using Restaurant.Inventory.Settings;
using Restaurant.Products.Entities;
using Restaurant.Products.Enums;
using Restaurant.Recipes;
using Restaurant.Recipes.EntityFrameworkCore;
using Restaurant.Shared.Data;
using Restaurant.Sync.Bootstrap;
using Restaurant.Sync.Dtos;
using Restaurant.Sync.Localization;
using Restaurant.Sync.Services;
using Shouldly;
using System;
using System.Linq;
using System.Threading.Tasks;
using Volo.Abp;
using Volo.Abp.Authorization;
using Volo.Abp.Domain.Repositories;
using Volo.Abp.EntityFrameworkCore;
using Volo.Abp.MultiTenancy;
using Volo.Abp.SettingManagement;
using Xunit;

namespace Restaurant.Sync.Tests.Bootstrap;

/// <summary>
/// Hazırlık kartı: geçişi durduran engeller ve kutunun 1 adetlik satışta "yetersiz stok" diye
/// reddedeceği ürün sayısı. Veri bir kiracıda kurulur ve kart host ucundan (kiracılar arası)
/// okunur; kiracı ucu ayrıca şube erişimiyle sınanır.
/// </summary>
public class CutoverReadiness_Tests : SyncIntegrationTestBase
{
    private readonly IHostBranchBootstrapAppService _hostAppService;
    private readonly IBranchBootstrapAppService _tenantAppService;
    private readonly BootstrapCutoverPreconditionChecker _checker;
    private readonly BranchBoxManager _boxManager;
    private readonly ICurrentTenant _currentTenant;

    private readonly Guid _tenantId = Guid.NewGuid();
    private readonly Guid _branchId = Guid.NewGuid();
    private Guid _categoryId;

    public CutoverReadiness_Tests()
    {
        _hostAppService = GetRequiredService<IHostBranchBootstrapAppService>();
        _tenantAppService = GetRequiredService<IBranchBootstrapAppService>();
        _checker = GetRequiredService<BootstrapCutoverPreconditionChecker>();
        _boxManager = GetRequiredService<BranchBoxManager>();
        _currentTenant = GetRequiredService<ICurrentTenant>();
    }

    /* ========================================
     * ENGELLER
     * ======================================== */

    [Fact]
    public async Task Should_Block_When_Box_Is_Pending()
    {
        var boxId = await CreateBoxAsync(enrolled: false);
        await CreateDirectLinkedProductAsync(perUnit: 1m, balance: 10m);

        var readiness = await ReadAsHostAsync(boxId);

        readiness.BoxStatus.ShouldBe("Pending");
        readiness.Blockers.ShouldBe(new[] { BootstrapCutoverBlockers.BoxNotEnrolled });
        readiness.IsSatisfied.ShouldBeFalse();
    }

    /// <summary>
    /// Satış kaydı kapalı, varyantı pasif ve ürünü pasif kalemler satışa açık sayılmaz; satır ekleme
    /// yolu bunları reddeder. Geçişin kapısı aynı engelle durur ve engeli adıyla söyler.
    /// </summary>
    [Fact]
    public async Task Should_Block_And_Reject_Start_When_No_Product_Is_Sale_Enabled()
    {
        var boxId = await CreateBoxAsync(enrolled: true);
        await CreateDirectLinkedProductAsync(perUnit: 1m, balance: 10m, availableForSale: false);
        await CreateDirectLinkedProductAsync(perUnit: 1m, balance: 10m, variantActive: false);
        await CreateDirectLinkedProductAsync(perUnit: 1m, balance: 10m, productActive: false);

        var readiness = await ReadAsHostAsync(boxId);

        readiness.SaleEnabledProductCount.ShouldBe(0);
        readiness.Blockers.ShouldBe(new[] { BootstrapCutoverBlockers.NoSaleEnabledProducts });

        var expectedName = GetRequiredService<IStringLocalizer<SyncResource>>()[
            BootstrapCutoverBlockers.LocalizationKey(BootstrapCutoverBlockers.NoSaleEnabledProducts)].Value;

        var exception = await InTenantAsync(async () =>
        {
            var box = await GetRequiredService<IRepository<BranchBox, Guid>>().GetAsync(boxId);
            return await Should.ThrowAsync<BusinessException>(() => _checker.EnsureSatisfiedAsync(box));
        });

        exception.Code.ShouldBe(SyncErrorCodes.BootstrapCutoverPreconditionsFailed);
        exception.Data["Blockers"].ShouldBe(expectedName);
    }

    /* ========================================
     * STOK UYARISI
     * ======================================== */

    [Fact]
    public async Task Should_Warn_For_Direct_Linked_Product_With_Zero_Balance_And_Allow_Start()
    {
        var boxId = await CreateBoxAsync(enrolled: true);
        await CreateDirectLinkedProductAsync(perUnit: 1m, balance: 0m);
        await CreateDirectLinkedProductAsync(perUnit: 1m, balance: 5m);

        var readiness = await ReadAsHostAsync(boxId);

        readiness.SaleEnabledProductCount.ShouldBe(2);
        readiness.InsufficientStockProductCount.ShouldBe(1);
        readiness.Blockers.ShouldBeEmpty();
        readiness.IsSatisfied.ShouldBeTrue();

        // Uyarı geçişi durdurmaz: geçişin kapısı geçer.
        await InTenantAsync(async () =>
        {
            var box = await GetRequiredService<IRepository<BranchBox, Guid>>().GetAsync(boxId);
            await Should.NotThrowAsync(() => _checker.EnsureSatisfiedAsync(box));
            return true;
        });
    }

    [Fact]
    public async Task Should_Warn_For_Direct_Linked_Product_Without_Stock_Card()
    {
        var boxId = await CreateBoxAsync(enrolled: true);
        await CreateDirectLinkedProductAsync(perUnit: 1m, balance: null);

        var readiness = await ReadAsHostAsync(boxId);

        readiness.InsufficientStockProductCount.ShouldBe(1);
        readiness.Blockers.ShouldBeEmpty();
    }

    [Fact]
    public async Task Should_Warn_For_Recipe_Product_With_Short_Ingredient()
    {
        var boxId = await CreateBoxAsync(enrolled: true);
        var flour = await CreateDefinitionWithCardAsync(balance: 1m);
        var cheese = await CreateDefinitionWithCardAsync(balance: 0.1m);
        await CreateRecipeProductAsync((flour, 0.5m), (cheese, 0.2m));

        var readiness = await ReadAsHostAsync(boxId);

        readiness.InsufficientStockProductCount.ShouldBe(1);
    }

    [Fact]
    public async Task Should_Not_Warn_For_Recipe_Product_With_Enough_Ingredients()
    {
        var boxId = await CreateBoxAsync(enrolled: true);
        var flour = await CreateDefinitionWithCardAsync(balance: 1m);
        var cheese = await CreateDefinitionWithCardAsync(balance: 0.2m);
        await CreateRecipeProductAsync((flour, 0.5m), (cheese, 0.2m));

        var readiness = await ReadAsHostAsync(boxId);

        readiness.SaleEnabledProductCount.ShouldBe(1);
        readiness.InsufficientStockProductCount.ShouldBe(0);
    }

    /// <summary>Bileşenin kendisi satışa kapalı olsa da kombonun 1 adeti onun stoğundan düşer.</summary>
    [Fact]
    public async Task Should_Warn_For_Combo_With_Short_Component()
    {
        var boxId = await CreateBoxAsync(enrolled: true);
        var drink = await CreateDirectLinkedProductAsync(perUnit: 1m, balance: 10m, availableForSale: false);
        var fries = await CreateDirectLinkedProductAsync(perUnit: 0.5m, balance: 0.4m, availableForSale: false);
        await CreateComboAsync(drink, fries);

        var readiness = await ReadAsHostAsync(boxId);

        readiness.SaleEnabledProductCount.ShouldBe(1);
        readiness.InsufficientStockProductCount.ShouldBe(1);
    }

    [Fact]
    public async Task Should_Not_Show_Stock_Warning_When_Negative_Stock_Allowed()
    {
        var boxId = await CreateBoxAsync(enrolled: true);
        await CreateDirectLinkedProductAsync(perUnit: 1m, balance: 0m);
        await WithUnitOfWorkAsync(() => GetRequiredService<ISettingManager>()
            .SetForTenantAsync(_tenantId, InventorySettings.AllowNegativeStock, "true"));

        var readiness = await ReadAsHostAsync(boxId);

        readiness.SaleEnabledProductCount.ShouldBe(1);
        readiness.InsufficientStockProductCount.ShouldBeNull();
        readiness.IsSatisfied.ShouldBeTrue();
    }

    /// <summary>
    /// Stok tüketmeyen ürün (kuver) ve reçetesi olmayan reçeteli ürün sayılmaz. Reçetesiz satışı
    /// reddeden kiracıda ikincisini kutu yetersiz stokla değil "reçete yok" hatasıyla reddeder;
    /// o da sayılmaz. Bakiyesi 0 olan bağlı ürün sayımın çalıştığını gösterir.
    /// </summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Should_Not_Count_Product_That_Consumes_No_Stock(bool rejectSaleWithoutRecipe)
    {
        var boxId = await CreateBoxAsync(enrolled: true);
        await CreateVariantAsync(ProductStockMode.None);
        await CreateVariantAsync(ProductStockMode.Recipe);
        await CreateDirectLinkedProductAsync(perUnit: 1m, balance: 0m);
        await WithUnitOfWorkAsync(() => GetRequiredService<ISettingManager>()
            .SetForTenantAsync(_tenantId, InventorySettings.RejectSaleWithoutRecipe, rejectSaleWithoutRecipe.ToString()));

        var readiness = await ReadAsHostAsync(boxId);

        readiness.SaleEnabledProductCount.ShouldBe(3);
        readiness.InsufficientStockProductCount.ShouldBe(1);
    }

    /* ========================================
     * KİRACI UCU
     * ======================================== */

    [Fact]
    public async Task Should_Show_Readiness_To_Tenant_User_Only_For_Accessible_Branch()
    {
        var boxId = await CreateBoxAsync(enrolled: true);
        await CreateDirectLinkedProductAsync(perUnit: 1m, balance: 0m);
        var scope = GetRequiredService<IOrganizationUnitScopeProvider>();

        var readiness = await InTenantAsync(async () =>
        {
            scope.CommitAccessibleOrganizationUnitIds(new[] { _branchId });
            return await _tenantAppService.GetCutoverReadinessAsync(boxId);
        });

        readiness.SaleEnabledProductCount.ShouldBe(1);
        readiness.InsufficientStockProductCount.ShouldBe(1);

        await InTenantAsync(async () =>
        {
            scope.CommitAccessibleOrganizationUnitIds(new[] { Guid.NewGuid() });
            await Should.ThrowAsync<AbpAuthorizationException>(
                () => _tenantAppService.GetCutoverReadinessAsync(boxId));
            return true;
        });
    }

    /* ========================================
     * KURULUM
     * ======================================== */

    private Task<BootstrapCutoverReadinessDto> ReadAsHostAsync(Guid boxId)
    {
        return WithResultAsync(() => _hostAppService.GetCutoverReadinessAsync(boxId));
    }

    private async Task<Guid> CreateBoxAsync(bool enrolled)
    {
        return await InTenantAsync(async () =>
        {
            var box = await _boxManager.CreateAsync(_branchId, "Kutu");

            if (enrolled)
            {
                var token = await _boxManager.IssueEnrollmentTokenAsync(box.Id);
                await _boxManager.EnrollAsync(box.Id, token);
            }

            return box.Id;
        });
    }

    /// <summary>Stoğa doğrudan bağlı ürün; <paramref name="balance"/> null ise şubede stok kartı yok.</summary>
    private async Task<Guid> CreateDirectLinkedProductAsync(
        decimal perUnit,
        decimal? balance,
        bool availableForSale = true,
        bool variantActive = true,
        bool productActive = true)
    {
        var definitionId = balance.HasValue
            ? await CreateDefinitionWithCardAsync(balance.Value)
            : await CreateDefinitionAsync();

        return await CreateVariantAsync(
            ProductStockMode.DirectStockLink, definitionId, perUnit, availableForSale, variantActive, productActive);
    }

    private async Task<Guid> CreateVariantAsync(
        ProductStockMode stockMode,
        Guid? definitionId = null,
        decimal? perUnit = null,
        bool availableForSale = true,
        bool variantActive = true,
        bool productActive = true)
    {
        return await InTenantAsync(async () =>
        {
            var code = Guid.NewGuid().ToString("N")[..8];
            await EnsureCategoryAsync();

            var product = new Product(Guid.NewGuid(), $"Ürün {code}", $"PRD-{code}", _categoryId);
            product.SetTaxRate(0);
            if (!productActive)
            {
                product.Deactivate();
            }

            await GetRequiredService<IRepository<Product, Guid>>().InsertAsync(product, autoSave: true);

            var variant = new ProductVariant(Guid.NewGuid(), product.Id, null, $"VAR-{code}", 25m, "adet", "TRY", true);
            variant.SetStockMode(stockMode, definitionId, perUnit, definitionId.HasValue ? "kg" : null);
            if (!variantActive)
            {
                variant.Deactivate();
            }

            await GetRequiredService<IRepository<ProductVariant, Guid>>().InsertAsync(variant, autoSave: true);

            var link = new ProductOrganizationUnit(Guid.NewGuid(), variant.Id, _branchId);
            if (availableForSale)
            {
                link.Enable();
            }

            await GetRequiredService<IRepository<ProductOrganizationUnit, Guid>>().InsertAsync(link, autoSave: true);

            return variant.Id;
        });
    }

    private async Task CreateRecipeProductAsync(params (Guid DefinitionId, decimal Quantity)[] items)
    {
        var variantId = await CreateVariantAsync(ProductStockMode.Recipe);

        // Reçete bağlamının test şemasında malzeme FK'si Inventory'nin tablosuna değil, reçete
        // bağlamının kurduğu boş tanım tablosuna gider (InventoryTestsModule aynı sebeple FK'yi
        // kapatır). Yalnız bu yazım için kapatılır; bağlantı havuza dönmeden yeniden açılır.
        await InTenantAsync(async () =>
        {
            var recipe = new Recipe(Guid.NewGuid(), variantId, name: "Reçete");
            foreach (var (definitionId, quantity) in items)
            {
                recipe.AddItem(definitionId, quantity, "kg");
            }

            var dbContext = await GetRequiredService<IDbContextProvider<RecipeDbContext>>().GetDbContextAsync();
            await dbContext.Database.OpenConnectionAsync();
            try
            {
                await dbContext.Database.ExecuteSqlRawAsync("PRAGMA foreign_keys = OFF;");
                await GetRequiredService<IRepository<Recipe, Guid>>().InsertAsync(recipe, autoSave: true);
            }
            finally
            {
                await dbContext.Database.ExecuteSqlRawAsync("PRAGMA foreign_keys = ON;");
                await dbContext.Database.CloseConnectionAsync();
            }

            return true;
        });
    }

    private async Task CreateComboAsync(params Guid[] componentVariantIds)
    {
        var comboId = await CreateVariantAsync(ProductStockMode.Composite);

        await InTenantAsync(async () =>
        {
            var components = GetRequiredService<IRepository<ProductComponent, Guid>>();
            foreach (var componentVariantId in componentVariantIds)
            {
                await components.InsertAsync(
                    new ProductComponent(Guid.NewGuid(), comboId, componentVariantId, 1m), autoSave: true);
            }

            return true;
        });
    }

    private async Task<Guid> CreateDefinitionAsync()
    {
        return await InTenantAsync(async () =>
        {
            var code = Guid.NewGuid().ToString("N")[..8];
            var definition = new IngredientDefinition(
                Guid.NewGuid(), $"Malzeme {code}", $"ING-{code}", new UnitOfMeasure("kg", "Kilogram", UnitType.Weight));
            await GetRequiredService<IRepository<IngredientDefinition, Guid>>().InsertAsync(definition, autoSave: true);

            return definition.Id;
        });
    }

    private async Task<Guid> CreateDefinitionWithCardAsync(decimal balance)
    {
        var definitionId = await CreateDefinitionAsync();

        await InTenantAsync(async () =>
        {
            var card = new Ingredient(IngredientStockCardId.Create(_tenantId, definitionId, _branchId), definitionId, 10m)
                { OrganizationUnitId = _branchId };
            if (balance != 0m)
            {
                card.AdjustStock(balance, "Açılış stoğu");
            }

            await GetRequiredService<IRepository<Ingredient, Guid>>().InsertAsync(card, autoSave: true);
            return true;
        });

        return definitionId;
    }

    private async Task EnsureCategoryAsync()
    {
        if (_categoryId != Guid.Empty)
        {
            return;
        }

        var code = Guid.NewGuid().ToString("N")[..8];
        var category = new ProductCategory(Guid.NewGuid(), $"Kategori {code}", $"CAT-{code}");
        category.SetTaxRate(0);
        await GetRequiredService<IRepository<ProductCategory, Guid>>().InsertAsync(category, autoSave: true);
        _categoryId = category.Id;
    }

    private async Task<T> InTenantAsync<T>(Func<Task<T>> action)
    {
        using (_currentTenant.Change(_tenantId))
        {
            return await WithResultAsync(action);
        }
    }

    private async Task<T> WithResultAsync<T>(Func<Task<T>> action)
    {
        T result = default!;
        await WithUnitOfWorkAsync(async () => result = await action());

        return result;
    }
}
