using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Restaurant.Inventory;
using Restaurant.Inventory.Entities;
using Restaurant.Products.Dtos;
using Restaurant.Products.Entities;
using Restaurant.Products.Enums;
using Restaurant.Products.Services;
using Restaurant.Products.Tests.Fakes;
using Restaurant.Recipes;
using Restaurant.Recipes.Repositories;
using Restaurant.Shared;
using Restaurant.Shared.Data;
using Restaurant.Shared.Enums;
using Restaurant.Shared.Features;
using Restaurant.Shared.Organizations;
using Shouldly;
using Volo.Abp;
using Volo.Abp.Data;
using Volo.Abp.Domain.Entities;
using Volo.Abp.Domain.Repositories;
using Volo.Abp.Features;
using Xunit;

namespace Restaurant.Products.Tests.ApplicationServices;

public class ProductsAppService_Tests : ProductIntegrationTestBase
{
    private readonly IProductsAppService _productsAppService;
    private readonly IProductVariantsAppService _productVariantsAppService;
    private readonly IProductAvailabilityAppService _availabilityAppService;
    private readonly IRepository<Product, Guid> _productRepository;
    private readonly IRepository<ProductCategory, Guid> _categoryRepository;
    private readonly IRepository<ProductOrganizationUnit, Guid> _productOrganizationUnitRepository;
    private readonly IRepository<IngredientDefinition, Guid> _ingredientDefinitionRepository;
    private readonly IRepository<Ingredient, Guid> _ingredientRepository;
    private readonly ICurrentOrganizationUnit _currentOu;
    private readonly IDataFilter _dataFilter;
    private readonly QueryCountInterceptor _queryCounter;
    private readonly ProductManager _productManager;
    private readonly FakeFeatureChecker _featureChecker;

    public ProductsAppService_Tests()
    {
        _productsAppService = GetRequiredService<IProductsAppService>();
        _productVariantsAppService = GetRequiredService<IProductVariantsAppService>();
        _availabilityAppService = GetRequiredService<IProductAvailabilityAppService>();
        _productRepository = GetRequiredService<IRepository<Product, Guid>>();
        _categoryRepository = GetRequiredService<IRepository<ProductCategory, Guid>>();
        _productOrganizationUnitRepository = GetRequiredService<IRepository<ProductOrganizationUnit, Guid>>();
        _ingredientDefinitionRepository = GetRequiredService<IRepository<IngredientDefinition, Guid>>();
        _ingredientRepository = GetRequiredService<IRepository<Ingredient, Guid>>();
        _currentOu = GetRequiredService<ICurrentOrganizationUnit>();
        _dataFilter = GetRequiredService<IDataFilter>();
        _queryCounter = GetRequiredService<QueryCountInterceptor>();
        _productManager = GetRequiredService<ProductManager>();
        _featureChecker = (FakeFeatureChecker)GetRequiredService<IFeatureChecker>();
    }

    /// <summary>bkz. REST-265 kabul kriteri "yeni kayıt oluşturma kotayı aşıyorsa reddediliyor" +
    /// "mevcut kayıtlar etkilenmiyor - silinmiyor, engellenmiyor".</summary>
    [Fact]
    public async Task CreateAsync_Should_Throw_QuotaExceeded_When_MaxProducts_Reached()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var category = await CreateTestCategoryAsync();
            // bkz. OrganizationUnitAppService_Tests.CreateAsync_Should_Throw_QuotaExceeded... İLE AYNI
            // gerekçe - sınırı MEVCUT sayıya GÖRELİ kur, testin veri sırasından bağımsız olsun.
            var baselineCount = (int)await _productRepository.GetCountAsync();
            _featureChecker.SetQuota(QuotaFeatures.MaxProducts, baselineCount + 1);
            try
            {
                var first = await _productsAppService.CreateAsync(NewProduct("Kota Ürünü 1", "QUOTA-001", category.Id));
                first.ShouldNotBeNull();

                var exception = await Should.ThrowAsync<BusinessException>(() =>
                    _productsAppService.CreateAsync(NewProduct("Kota Ürünü 2", "QUOTA-002", category.Id)));

                exception.Code.ShouldBe(SharedErrorCodes.QuotaExceeded);
                exception.Data["CurrentCount"].ShouldBe(baselineCount + 1);
                exception.Data["Limit"].ShouldBe(baselineCount + 1);

                // bkz. REST-265 kabul kriteri "mevcut kayıtlar etkilenmiyor" - ilk ürün reddedilen
                // ikinci denemeden SONRA da hâlâ okunabilir olmalı.
                var stillThere = await _productsAppService.GetAsync(first.Id);
                stillThere.ShouldNotBeNull();
            }
            finally
            {
                _featureChecker.SetQuota(QuotaFeatures.MaxProducts, QuotaFeatures.Unlimited);
            }
        });
    }

    #region Create

    [Fact]
    public async Task Should_Create_Product_When_Input_Is_Valid()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var ouId = Guid.NewGuid();
            _currentOu.Change(ouId);
            var category = await CreateTestCategoryAsync();

            var dto = await _productsAppService.CreateAsync(new CreateProductDto
            {
                Name = "Margherita Pizza",
                Code = "PZ-001",
                CategoryId = category.Id,
                Price = 100m,
                Unit = "pcs",
                Currency = "TRY"
            });

            dto.ShouldNotBeNull();
            dto.Id.ShouldNotBe(Guid.Empty);
            dto.Name.ShouldBe("Margherita Pizza");
            dto.Code.ShouldBe("PZ-001");
            dto.CategoryId.ShouldBe(category.Id);
            dto.CategoryName.ShouldBe(category.Name);
            dto.IsActive.ShouldBeTrue();
            dto.IsAvailableInMenu.ShouldBeTrue();

            var enabledOuIds = await _availabilityAppService.GetOrganizationUnitIdsAsync(dto.Id);
            enabledOuIds.ShouldContain(ouId);
        });
    }

    /// <summary>
    /// Product artık tenant geneli bir katalog kaydı; oluşturmak için seçili bir current OU
    /// zorunlu değil. Current OU seçili değilse ürün hiçbir şubede otomatik açılmaz.
    /// </summary>
    [Fact]
    public async Task Should_Create_Product_Without_Any_Branch_When_No_Current_OrganizationUnit_Selected()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            _currentOu.Change(null);
            var category = await CreateTestCategoryAsync();

            var dto = await _productsAppService.CreateAsync(new CreateProductDto
            {
                Name = "No OU Product",
                Code = "NOOU-001",
                CategoryId = category.Id,
                Price = 10m
            });

            dto.ShouldNotBeNull();

            var enabledOuIds = await _availabilityAppService.GetOrganizationUnitIdsAsync(dto.Id);
            enabledOuIds.ShouldBeEmpty();
        });
    }

    [Fact]
    public async Task Should_Throw_When_Creating_Product_With_NonExistent_Category()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            _currentOu.Change(Guid.NewGuid());

            var exception = await Assert.ThrowsAsync<BusinessException>(async () =>
            {
                await _productsAppService.CreateAsync(new CreateProductDto
                {
                    Name = "Orphan Product",
                    Code = "ORPH-001",
                    CategoryId = Guid.NewGuid(),
                    Price = 10m
                });
            });

            exception.Code.ShouldBe("Product:CategoryNotFound");
        });
    }

    [Fact]
    public async Task Should_Throw_When_Creating_Product_With_Inactive_Category()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            _currentOu.Change(Guid.NewGuid());
            var category = await CreateTestCategoryAsync();
            category.Deactivate();
            await _categoryRepository.UpdateAsync(category, autoSave: true);

            var exception = await Assert.ThrowsAsync<BusinessException>(async () =>
            {
                await _productsAppService.CreateAsync(new CreateProductDto
                {
                    Name = "Inactive Category Product",
                    Code = "INACT-CAT-001",
                    CategoryId = category.Id,
                    Price = 10m
                });
            });

            exception.Code.ShouldBe("Product:CategoryNotFound");
        });
    }

    [Fact]
    public async Task Should_Throw_When_Creating_Product_With_Duplicate_Code()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            _currentOu.Change(Guid.NewGuid());
            var category = await CreateTestCategoryAsync();

            await _productsAppService.CreateAsync(new CreateProductDto
            {
                Name = "First Product",
                Code = "DUP-001",
                CategoryId = category.Id,
                Price = 10m
            });

            var exception = await Assert.ThrowsAsync<BusinessException>(async () =>
            {
                await _productsAppService.CreateAsync(new CreateProductDto
                {
                    Name = "Second Product",
                    Code = "DUP-001",
                    CategoryId = category.Id,
                    Price = 20m
                });
            });

            exception.Code.ShouldBe("Product:DuplicateCode");
        });
    }

    [Fact]
    public async Task Should_Hide_Product_From_Menu_When_Requested_On_Create()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            _currentOu.Change(Guid.NewGuid());
            var category = await CreateTestCategoryAsync();

            var dto = await _productsAppService.CreateAsync(new CreateProductDto
            {
                Name = "Hidden Product",
                Code = "HID-001",
                CategoryId = category.Id,
                Price = 10m,
                IsAvailableInMenu = false
            });

            dto.IsAvailableInMenu.ShouldBeFalse();
        });
    }

    #endregion

    #region Get / GetList / Lookup

    [Fact]
    public async Task Should_Get_Product_By_Id()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            _currentOu.Change(Guid.NewGuid());
            var category = await CreateTestCategoryAsync();
            var created = await _productsAppService.CreateAsync(new CreateProductDto
            {
                Name = "Gettable Product",
                Code = "GET-001",
                CategoryId = category.Id,
                Price = 15m
            });

            var fetched = await _productsAppService.GetAsync(created.Id);

            fetched.Id.ShouldBe(created.Id);
            fetched.Name.ShouldBe("Gettable Product");
            fetched.CategoryName.ShouldBe(category.Name);
        });
    }

    [Fact]
    public async Task Should_Throw_EntityNotFoundException_When_Product_Does_Not_Exist()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            // ABP GetAsync generic EntityNotFoundException<TEntity> fırlatır (EntityNotFoundException'dan türer),
            // bu yüzden Assert.ThrowsAsync<T> yerine assignable-type kontrolü kullanılıyor.
            var exception = await Record.ExceptionAsync(async () =>
            {
                await _productsAppService.GetAsync(Guid.NewGuid());
            });

            exception.ShouldNotBeNull();
            exception.ShouldBeAssignableTo<EntityNotFoundException>();
        });
    }

    [Fact]
    public async Task Should_Filter_List_By_CategoryId()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            _currentOu.Change(Guid.NewGuid());
            var category1 = await CreateTestCategoryAsync("Cat A", "CAT-A");
            var category2 = await CreateTestCategoryAsync("Cat B", "CAT-B");

            await _productsAppService.CreateAsync(NewProduct("P1", "FLT-001", category1.Id));
            await _productsAppService.CreateAsync(NewProduct("P2", "FLT-002", category2.Id));

            var result = await _productsAppService.GetListAsync(new GetProductListInput
            {
                CategoryIds = new List<Guid> { category1.Id }
            });

            result.Items.ShouldAllBe(p => p.CategoryId == category1.Id);
            result.Items.ShouldContain(p => p.Code == "FLT-001");
            result.Items.ShouldNotContain(p => p.Code == "FLT-002");
        });
    }

    [Fact]
    public async Task Should_Filter_List_By_IsActive()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            _currentOu.Change(Guid.NewGuid());
            var category = await CreateTestCategoryAsync();

            var active = await _productsAppService.CreateAsync(NewProduct("Active", "ACT-101", category.Id));
            var inactive = await _productsAppService.CreateAsync(NewProduct("Inactive", "INACT-101", category.Id));
            await _productsAppService.DeactivateAsync(inactive.Id);

            var result = await _productsAppService.GetListAsync(new GetProductListInput { IsActive = true });

            result.Items.ShouldContain(p => p.Id == active.Id);
            result.Items.ShouldNotContain(p => p.Id == inactive.Id);
        });
    }

    [Fact]
    public async Task Should_Filter_List_By_Text_Matching_Name_Or_Code()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            _currentOu.Change(Guid.NewGuid());
            var category = await CreateTestCategoryAsync();

            await _productsAppService.CreateAsync(NewProduct("Special Lahmacun", "LAH-001", category.Id));
            await _productsAppService.CreateAsync(NewProduct("Ayran", "AYR-001", category.Id));

            var result = await _productsAppService.GetListAsync(new GetProductListInput { Filter = "Lahmacun" });

            result.Items.ShouldContain(p => p.Code == "LAH-001");
            result.Items.ShouldNotContain(p => p.Code == "AYR-001");
        });
    }

    [Fact]
    public async Task Should_Sort_List_By_Price_Descending()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            _currentOu.Change(Guid.NewGuid());
            var category = await CreateTestCategoryAsync();

            await _productsAppService.CreateAsync(NewProduct("Cheap", "SORT-001", category.Id, 10m));
            await _productsAppService.CreateAsync(NewProduct("Expensive", "SORT-002", category.Id, 90m));

            var result = await _productsAppService.GetListAsync(new GetProductListInput
            {
                Sorting = "Price DESC",
                CategoryIds = new List<Guid> { category.Id }
            });

            result.Items.First().Code.ShouldBe("SORT-002");
        });
    }

    [Fact]
    public async Task Should_Respect_Paging_In_GetListAsync()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            _currentOu.Change(Guid.NewGuid());
            var category = await CreateTestCategoryAsync();

            for (var i = 0; i < 5; i++)
            {
                await _productsAppService.CreateAsync(NewProduct($"Page {i}", $"PAGE-{i:000}", category.Id));
            }

            var result = await _productsAppService.GetListAsync(new GetProductListInput
            {
                CategoryIds = new List<Guid> { category.Id },
                SkipCount = 0,
                MaxResultCount = 2
            });

            result.TotalCount.ShouldBeGreaterThanOrEqualTo(5);
            result.Items.Count.ShouldBe(2);
        });
    }

    [Fact]
    public async Task Should_Get_Lookup_With_Active_Products_Only()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            _currentOu.Change(Guid.NewGuid());
            var category = await CreateTestCategoryAsync();

            var active = await _productsAppService.CreateAsync(NewProduct("Lookup Active", "LKP-001", category.Id));
            var inactive = await _productsAppService.CreateAsync(NewProduct("Lookup Inactive", "LKP-002", category.Id));
            await _productsAppService.DeactivateAsync(inactive.Id);

            var lookup = await _productsAppService.GetLookupAsync();

            lookup.ShouldContain(p => p.ProductId == active.Id);
            lookup.ShouldNotContain(p => p.ProductId == inactive.Id);
        });
    }

    #endregion

    #region Update

    [Fact]
    public async Task Should_Update_Product_Fields()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            _currentOu.Change(Guid.NewGuid());
            var category = await CreateTestCategoryAsync();
            var created = await _productsAppService.CreateAsync(NewProduct("Original", "UPD-001", category.Id, 10m));

            var updated = await _productsAppService.UpdateAsync(created.Id, new UpdateProductDto
            {
                Name = "Updated Name",
                CategoryId = category.Id,
                Price = 25m,
                Unit = "portion",
                IsAvailableInMenu = false,
                DisplayOrder = 5
            });

            updated.Name.ShouldBe("Updated Name");
            updated.Price.ShouldBe(25m);
            updated.Unit.ShouldBe("portion");
            updated.IsAvailableInMenu.ShouldBeFalse();
            updated.DisplayOrder.ShouldBe(5);
        });
    }

    [Fact]
    public async Task Should_Throw_When_Updating_Product_To_NonExistent_Category()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            _currentOu.Change(Guid.NewGuid());
            var category = await CreateTestCategoryAsync();
            var created = await _productsAppService.CreateAsync(NewProduct("Original", "UPD-002", category.Id, 10m));

            var exception = await Assert.ThrowsAsync<BusinessException>(async () =>
            {
                await _productsAppService.UpdateAsync(created.Id, new UpdateProductDto
                {
                    Name = "Original",
                    CategoryId = Guid.NewGuid(),
                    Price = 10m,
                    Unit = "pcs"
                });
            });

            exception.Code.ShouldBe("Product:CategoryNotFound");
        });
    }

    /// <summary>
    /// Maliyet artık o anki (ambient) şubenin ProductOrganizationUnit kaydından geliyor
    /// (bkz. ProductManager.SetProductPriceAsync); ProductsAppService.UpdateAsync bunu
    /// _currentOu.Id ile açıkça geçiyor.
    /// </summary>
    [Fact]
    public async Task Should_Enforce_Minimum_Profit_Margin_When_Updating_Price()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var ouId = Guid.NewGuid();
            _currentOu.Change(ouId);
            var category = await CreateTestCategoryAsync();
            var created = await _productsAppService.CreateAsync(NewProduct("Margin Product", "MARGIN-001", category.Id, 100m));

            // CreateAsync ürünü ambient şubede otomatik açtığı için satır zaten var.
            var defaultVariant = await _productManager.GetDefaultVariantAsync(created.Id);
            var link = await _productOrganizationUnitRepository.FirstOrDefaultAsync(
                x => x.ProductVariantId == defaultVariant.Id && x.OrganizationUnitId == ouId);
            link.ShouldNotBeNull();
            link!.UpdateCost(90m, "TRY", Guid.NewGuid(), 1); // %20 altında marj gerektirecek bir maliyet
            await _productOrganizationUnitRepository.UpdateAsync(link, autoSave: true);

            // 95 fiyat -> ~%5.5 kar marjı, minimum %20'nin altında -> reddedilmeli
            await Assert.ThrowsAsync<BusinessException>(async () =>
            {
                await _productsAppService.UpdateAsync(created.Id, new UpdateProductDto
                {
                    Name = "Margin Product",
                    CategoryId = category.Id,
                    Price = 95m,
                    Unit = "pcs"
                });
            });
        });
    }

    #endregion

    #region Delete / Activate / Deactivate

    [Fact]
    public async Task Should_Delete_Product()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            _currentOu.Change(Guid.NewGuid());
            var category = await CreateTestCategoryAsync();
            var created = await _productsAppService.CreateAsync(NewProduct("To Delete", "DEL-001", category.Id));

            await _productsAppService.DeleteAsync(created.Id);

            var exists = await _productRepository.AnyAsync(p => p.Id == created.Id);
            exists.ShouldBeFalse();
        });
    }

    [Fact]
    public async Task Should_Activate_And_Deactivate_Product()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            _currentOu.Change(Guid.NewGuid());
            var category = await CreateTestCategoryAsync();
            var created = await _productsAppService.CreateAsync(NewProduct("Togglable", "TOG-001", category.Id));

            var deactivated = await _productsAppService.DeactivateAsync(created.Id);
            deactivated.IsActive.ShouldBeFalse();

            var reactivated = await _productsAppService.ActivateAsync(created.Id);
            reactivated.IsActive.ShouldBeTrue();
        });
    }

    /// <summary>
    /// REST-77: reçetesi olan bir ürün silinirse reçete "sahipsiz" (dangling ProductId) kalır -
    /// bu yüzden ProductsAppService.DeleteAsync, ürüne bağlı aktif bir reçete varsa engelliyor.
    /// </summary>
    [Fact]
    public async Task Should_Not_Delete_Product_With_Active_Recipe()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            _currentOu.Change(Guid.NewGuid());
            var category = await CreateTestCategoryAsync();
            var created = await _productsAppService.CreateAsync(NewProduct("Has Recipe", "REC-001", category.Id));

            var recipeRepository = GetRequiredService<IRecipeRepository>();
            var defaultVariant = await _productManager.GetDefaultVariantAsync(created.Id);
            var recipe = new Recipe(Guid.NewGuid(), defaultVariant.Id, name: "Main Recipe");
            await recipeRepository.InsertAsync(recipe, autoSave: true);

            var exception = await Assert.ThrowsAsync<BusinessException>(async () =>
            {
                await _productsAppService.DeleteAsync(created.Id);
            });

            exception.Code.ShouldBe(ProductErrorCodes.ProductHasActiveRecipe);
            exception.Data["RecipeNames"].ShouldBe("Main Recipe");

            var stillExists = await _productRepository.AnyAsync(p => p.Id == created.Id);
            stillExists.ShouldBeTrue();
        });
    }

    /// <summary>
    /// Reçete pasifleştirilmişse ürünü silme engeli devreye girmemeli.
    /// </summary>
    [Fact]
    public async Task Should_Delete_Product_When_Recipe_Is_Inactive()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            _currentOu.Change(Guid.NewGuid());
            var category = await CreateTestCategoryAsync();
            var created = await _productsAppService.CreateAsync(NewProduct("Has Inactive Recipe", "REC-002", category.Id));

            var recipeRepository = GetRequiredService<IRecipeRepository>();
            var defaultVariant = await _productManager.GetDefaultVariantAsync(created.Id);
            var recipe = new Recipe(Guid.NewGuid(), defaultVariant.Id, name: "Old Recipe");
            recipe.Deactivate();
            await recipeRepository.InsertAsync(recipe, autoSave: true);

            await _productsAppService.DeleteAsync(created.Id);

            var exists = await _productRepository.AnyAsync(p => p.Id == created.Id);
            exists.ShouldBeFalse();
        });
    }

    #endregion

    #region Organization Unit availability

    /// <summary>
    /// Product tenant geneli bir katalog kaydı: IMultiOrganizationUnit filtresi açık olsa bile
    /// kimliğiyle başka bir şube bağlamından erişilir. LİSTE ise geçerli şubeye göre süzülür:
    /// yalnız o şubede satışa açık ürünler döner (ProductOrganizationUnit ara tablosu). Karar
    /// 2026-10-01: liste şubeye göre süzülmeli; önceki "liste şubeden bağımsızdır" beklentisi kaldırıldı.
    /// </summary>
    [Fact]
    public async Task Should_List_Only_Products_On_Sale_In_Current_OrganizationUnit_But_Get_By_Id_Regardless()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            using (_dataFilter.Enable<IMultiOrganizationUnit>())
            {
                var ou1 = Guid.NewGuid();
                var ou2 = Guid.NewGuid();
                var category = await CreateTestCategoryAsync();

                _currentOu.Change(ou1);
                var product = await _productsAppService.CreateAsync(NewProduct("Tenant Wide Product", "TW-001", category.Id));

                var ou1Result = await _productsAppService.GetListAsync(new GetProductListInput());
                ou1Result.Items.ShouldContain(p => p.Id == product.Id);

                _currentOu.Change(ou2);
                var ou2Result = await _productsAppService.GetListAsync(new GetProductListInput());
                ou2Result.Items.ShouldNotContain(p => p.Id == product.Id);

                var fetched = await Record.ExceptionAsync(async () => await _productsAppService.GetAsync(product.Id));
                fetched.ShouldBeNull();
            }
        });
    }

    /// <summary>
    /// GetAvailableProductsAsync, ProductOrganizationUnit ara tablosu üzerinden yalnızca
    /// verilen şubede satışa açık ürünleri döndürmeli.
    /// </summary>
    [Fact]
    public async Task Should_Only_Return_Products_Enabled_For_Given_OrganizationUnit()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            using (_dataFilter.Enable<IMultiOrganizationUnit>())
            {
                var ou1 = Guid.NewGuid();
                var ou2 = Guid.NewGuid();
                var category = await CreateTestCategoryAsync();

                _currentOu.Change(ou1);
                var product = await _productsAppService.CreateAsync(NewProduct("OU1 Only Product", "OU1-ONLY-001", category.Id));

                var ou1Result = await _availabilityAppService.GetAvailableProductsAsync(ou1, new GetProductListInput());
                ou1Result.Items.ShouldContain(p => p.ProductId == product.Id);

                var ou2Result = await _availabilityAppService.GetAvailableProductsAsync(ou2, new GetProductListInput());
                ou2Result.Items.ShouldNotContain(p => p.ProductId == product.Id);

                await _availabilityAppService.EnableAsync(product.Id, ou2);

                ou2Result = await _availabilityAppService.GetAvailableProductsAsync(ou2, new GetProductListInput());
                ou2Result.Items.ShouldContain(p => p.ProductId == product.Id);

                await _availabilityAppService.DisableAsync(product.Id, ou2);

                ou2Result = await _availabilityAppService.GetAvailableProductsAsync(ou2, new GetProductListInput());
                ou2Result.Items.ShouldNotContain(p => p.ProductId == product.Id);
            }
        });
    }

    [Fact]
    public async Task Should_Include_Product_Variants_In_GetListAsync()
    {
        var productId = Guid.Empty;
        var extraVariantId = Guid.Empty;

        await WithUnitOfWorkAsync(async () =>
        {
            var category = await CreateTestCategoryAsync();
            var product = await _productsAppService.CreateAsync(NewProduct("Variant Product", "VAR-LIST-001", category.Id));
            productId = product.Id;

            var extraVariant = await _productVariantsAppService.CreateAsync(product.Id, new CreateProductVariantDto
            {
                Name = "Large",
                Code = "VAR-LIST-001-L",
                Price = 25m,
                Unit = "pcs",
                Currency = "TRY"
            });
            extraVariantId = extraVariant.Id;
        });

        await WithUnitOfWorkAsync(async () =>
        {
            var result = await _productsAppService.GetListAsync(new GetProductListInput { Filter = "VAR-LIST-001" });
            var product = result.Items.Single(x => x.Id == productId);

            product.Variants.Count.ShouldBe(2);
            product.Variants.ShouldContain(x => x.IsDefault);
            product.Variants.ShouldContain(x => x.Id == extraVariantId && x.Name == "Large");
        });
    }

    [Fact]
    public async Task GetAvailableProductsAsync_Should_Return_Effective_Price_For_Selected_Sales_Channel()
    {
        var ouId = Guid.NewGuid();
        Guid productId = default;

        await WithUnitOfWorkAsync(async () =>
        {
            _currentOu.Change(ouId);
            var category = await CreateTestCategoryAsync();
            var product = await _productsAppService.CreateAsync(
                NewProduct("Channel Priced Product", "CHANNEL-PRICE-001", category.Id));
            productId = product.Id;
            var variant = await _productManager.GetDefaultVariantAsync(product.Id);

            await _productManager.SetVariantPriceForChannelAsync(
                variant.Id, ouId, salesChannel: null, price: 120m, validateMargin: false);
            await _productManager.SetVariantPriceForChannelAsync(
                variant.Id, ouId, SalesChannel.Phone, price: 150m, validateMargin: false);
        });

        await WithUnitOfWorkAsync(async () =>
        {
            _currentOu.Change(ouId);
            var phoneResult = await _availabilityAppService.GetAvailableProductsAsync(
                ouId, new GetProductListInput { SalesChannel = (int)SalesChannel.Phone });
            var onlineResult = await _availabilityAppService.GetAvailableProductsAsync(
                ouId, new GetProductListInput { SalesChannel = (int)SalesChannel.OnlinePlatform });

            phoneResult.Items.Single(x => x.ProductId == productId).Price.ShouldBe(150m);
            onlineResult.Items.Single(x => x.ProductId == productId).Price.ShouldBe(120m);
        });
    }

    /// <summary>
    /// REST-75: GetAvailableProductsAsync artık ürün başına ayrı kategori/ProductOrganizationUnit
    /// sorgusu atmıyor - sayfa başına sorgu sayısı ürün sayısından bağımsız (sabit) olmalı.
    /// </summary>
    [Fact]
    public async Task GetAvailableProductsAsync_Should_Use_Constant_Number_Of_Queries_Regardless_Of_Product_Count()
    {
        var ouId = Guid.NewGuid();

        await WithUnitOfWorkAsync(async () =>
        {
            using (_dataFilter.Enable<IMultiOrganizationUnit>())
            {
                _currentOu.Change(ouId);
                var category = await CreateTestCategoryAsync();

                var first = await _productsAppService.CreateAsync(NewProduct("QCount Product 1", "QCOUNT-001", category.Id));
                var firstDefaultVariant = await _productManager.GetDefaultVariantAsync(first.Id);
                var firstLink = await _productOrganizationUnitRepository.FirstOrDefaultAsync(
                    x => x.ProductVariantId == firstDefaultVariant.Id && x.OrganizationUnitId == ouId);
                firstLink!.UpdateCost(10m, "TRY", Guid.NewGuid(), 1);
                await _productOrganizationUnitRepository.UpdateAsync(firstLink, autoSave: true);

                _queryCounter.Reset();
                await _availabilityAppService.GetAvailableProductsAsync(
                    ouId, new GetProductListInput { SalesChannel = (int)SalesChannel.Phone });
                var queriesForOneProduct = _queryCounter.Count;

                for (var i = 2; i <= 5; i++)
                {
                    var product = await _productsAppService.CreateAsync(NewProduct($"QCount Product {i}", $"QCOUNT-00{i}", category.Id));
                    var defaultVariant = await _productManager.GetDefaultVariantAsync(product.Id);
                    var link = await _productOrganizationUnitRepository.FirstOrDefaultAsync(
                        x => x.ProductVariantId == defaultVariant.Id && x.OrganizationUnitId == ouId);
                    link!.UpdateCost(10m, "TRY", Guid.NewGuid(), 1);
                    await _productOrganizationUnitRepository.UpdateAsync(link, autoSave: true);
                }

                _queryCounter.Reset();
                var fiveProductsResult = await _availabilityAppService.GetAvailableProductsAsync(
                    ouId, new GetProductListInput { SalesChannel = (int)SalesChannel.Phone });
                var queriesForFiveProducts = _queryCounter.Count;

                fiveProductsResult.Items.Count.ShouldBe(5);
                queriesForFiveProducts.ShouldBe(queriesForOneProduct);
            }
        });
    }

    [Fact]
    public async Task Should_Set_OrganizationUnits_As_Replace_All()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            using (_dataFilter.Enable<IMultiOrganizationUnit>())
            {
                var ou1 = Guid.NewGuid();
                var ou2 = Guid.NewGuid();
                var ou3 = Guid.NewGuid();
                var category = await CreateTestCategoryAsync();

                _currentOu.Change(ou1);
                var product = await _productsAppService.CreateAsync(NewProduct("Matrix Product", "MATRIX-001", category.Id));

                await _availabilityAppService.SetOrganizationUnitsAsync(product.Id, new() { ou2, ou3 });

                var enabledIds = await _availabilityAppService.GetOrganizationUnitIdsAsync(product.Id);
                enabledIds.ShouldContain(ou2);
                enabledIds.ShouldContain(ou3);
                enabledIds.ShouldNotContain(ou1);
            }
        });
    }

    #endregion

    #region Cost History (REST-201)

    /// <summary>
    /// bkz. yazma ve okuma AYRI WithUnitOfWorkAsync bloklarında: repository.GetListAsync ham bir
    /// LINQ sorgusu çalıştırıyor - AYNI (tamamlanmamış) UOW içinde henüz flush edilmemiş bir
    /// InsertAsync(autoSave: false) satırını GÖRMEZ (ör. ProductManager.UpdateProductCostForOrganizationUnitAsync).
    /// Üretimde bu sorun değil çünkü yazma ve okuma ayrı HTTP isteği/UOW'da gerçekleşiyor.
    /// </summary>
    [Fact]
    public async Task Should_Return_Cost_History_Ordered_By_ChangedAt_Ascending()
    {
        var ouId = Guid.NewGuid();
        Guid productId = default;

        await WithUnitOfWorkAsync(async () =>
        {
            _currentOu.Change(ouId);
            var category = await CreateTestCategoryAsync();
            var product = await _productsAppService.CreateAsync(NewProduct("Cost History Product", "COSTHIST-001", category.Id));
            productId = product.Id;
            var defaultVariant = await _productManager.GetDefaultVariantAsync(productId);

            var recipeId = Guid.NewGuid();
            await _productManager.UpdateProductCostForOrganizationUnitAsync(defaultVariant.Id, ouId, 10m, "TRY", recipeId, 1);
            await _productManager.UpdateProductCostForOrganizationUnitAsync(defaultVariant.Id, ouId, 15m, "TRY", recipeId, 2);
            await _productManager.UpdateProductCostForOrganizationUnitAsync(defaultVariant.Id, ouId, 12m, "TRY", recipeId, 3);
        });

        await WithUnitOfWorkAsync(async () =>
        {
            _currentOu.Change(ouId);
            var history = await _productsAppService.GetCostHistoryAsync(productId);

            history.Count.ShouldBe(3);
            history.Select(h => h.Cost).ShouldBe(new[] { 10m, 15m, 12m });
            history.Select(h => h.SourceRecipeVersionNumber).ShouldBe(new[] { 1, 2, 3 });
            history.ShouldAllBe(h => h.Currency == "TRY");
        });
    }

    /// <summary>bkz. ProductManager.UpdateProductCostForOrganizationUnitAsync - maliyet GERÇEKTEN değişmediyse yeni bir snapshot yazılmaz.</summary>
    [Fact]
    public async Task Should_Not_Duplicate_Snapshot_When_Cost_Unchanged()
    {
        var ouId = Guid.NewGuid();
        Guid productId = default;

        await WithUnitOfWorkAsync(async () =>
        {
            _currentOu.Change(ouId);
            var category = await CreateTestCategoryAsync();
            var product = await _productsAppService.CreateAsync(NewProduct("Stable Cost Product", "COSTHIST-002", category.Id));
            productId = product.Id;
            var defaultVariant = await _productManager.GetDefaultVariantAsync(productId);

            var recipeId = Guid.NewGuid();
            await _productManager.UpdateProductCostForOrganizationUnitAsync(defaultVariant.Id, ouId, 10m, "TRY", recipeId, 1);
            await _productManager.UpdateProductCostForOrganizationUnitAsync(defaultVariant.Id, ouId, 10m, "TRY", recipeId, 1);
        });

        await WithUnitOfWorkAsync(async () =>
        {
            _currentOu.Change(ouId);
            var history = await _productsAppService.GetCostHistoryAsync(productId);

            history.Count.ShouldBe(1);
        });
    }

    [Fact]
    public async Task Should_Only_Return_Cost_History_For_Current_OrganizationUnit()
    {
        var ou1 = Guid.NewGuid();
        var ou2 = Guid.NewGuid();
        Guid productId = default;

        await WithUnitOfWorkAsync(async () =>
        {
            using (_dataFilter.Enable<IMultiOrganizationUnit>())
            {
                var category = await CreateTestCategoryAsync();

                _currentOu.Change(ou1);
                var product = await _productsAppService.CreateAsync(NewProduct("Multi OU Cost Product", "COSTHIST-003", category.Id));
                productId = product.Id;
                var defaultVariant = await _productManager.GetDefaultVariantAsync(productId);

                var recipeId = Guid.NewGuid();
                await _productManager.UpdateProductCostForOrganizationUnitAsync(defaultVariant.Id, ou1, 10m, "TRY", recipeId, 1);
                await _productManager.UpdateProductCostForOrganizationUnitAsync(defaultVariant.Id, ou2, 99m, "TRY", recipeId, 1);
            }
        });

        await WithUnitOfWorkAsync(async () =>
        {
            using (_dataFilter.Enable<IMultiOrganizationUnit>())
            {
                _currentOu.Change(ou1);
                var ou1History = await _productsAppService.GetCostHistoryAsync(productId);
                ou1History.Count.ShouldBe(1);
                ou1History[0].Cost.ShouldBe(10m);

                _currentOu.Change(ou2);
                var ou2History = await _productsAppService.GetCostHistoryAsync(productId);
                ou2History.Count.ShouldBe(1);
                ou2History[0].Cost.ShouldBe(99m);
            }
        });
    }

    [Fact]
    public async Task Should_Filter_Cost_History_By_Date_Range()
    {
        var ouId = Guid.NewGuid();
        Guid productId = default;

        await WithUnitOfWorkAsync(async () =>
        {
            _currentOu.Change(ouId);
            var category = await CreateTestCategoryAsync();
            var product = await _productsAppService.CreateAsync(NewProduct("Dated Cost Product", "COSTHIST-004", category.Id));
            productId = product.Id;
            var defaultVariant = await _productManager.GetDefaultVariantAsync(productId);

            var recipeId = Guid.NewGuid();
            await _productManager.UpdateProductCostForOrganizationUnitAsync(defaultVariant.Id, ouId, 10m, "TRY", recipeId, 1);
        });

        await WithUnitOfWorkAsync(async () =>
        {
            _currentOu.Change(ouId);

            var future = await _productsAppService.GetCostHistoryAsync(productId, fromDate: DateTime.UtcNow.AddDays(1));
            future.ShouldBeEmpty();

            var past = await _productsAppService.GetCostHistoryAsync(productId, fromDate: DateTime.UtcNow.AddDays(-1));
            past.Count.ShouldBe(1);
        });
    }

    [Fact]
    public async Task Should_Throw_When_No_Current_OrganizationUnit_Selected_For_Cost_History()
    {
        Guid productId = default;

        await WithUnitOfWorkAsync(async () =>
        {
            _currentOu.Change(Guid.NewGuid());
            var category = await CreateTestCategoryAsync();
            var product = await _productsAppService.CreateAsync(NewProduct("No OU Cost Product", "COSTHIST-005", category.Id));
            productId = product.Id;
        });

        await WithUnitOfWorkAsync(async () =>
        {
            _currentOu.Change(null);

            var exception = await Assert.ThrowsAsync<BusinessException>(async () =>
            {
                await _productsAppService.GetCostHistoryAsync(productId);
            });

            exception.Code.ShouldBe(SharedErrorCodes.CurrentNotSelected);
        });
    }

    #endregion

    #region Helpers

    private static CreateProductDto NewProduct(string name, string code, Guid categoryId, decimal price = 10m)
    {
        return new CreateProductDto
        {
            Name = name,
            Code = code,
            CategoryId = categoryId,
            Price = price,
            Unit = "pcs",
            Currency = "TRY"
        };
    }

    private async Task<ProductCategory> CreateTestCategoryAsync(string name = "Test Category", string code = "TEST-CAT")
    {
        code = code == "TEST-CAT" ? $"TEST-CAT-{Guid.NewGuid():N}".Substring(0, 15) : code;
        var category = new ProductCategory(Guid.NewGuid(), name, code);
        return await _categoryRepository.InsertAsync(category, autoSave: true);
    }

    private async Task<IngredientDefinition> CreateTestIngredientDefinitionAsync(string name = "Test Ingredient", string baseUnitCode = "kg")
    {
        var baseUnit = new UnitOfMeasure(baseUnitCode, baseUnitCode, UnitType.Weight);
        var definition = new IngredientDefinition(
            Guid.NewGuid(), $"{name}-{Guid.NewGuid():N}", $"ING-{Guid.NewGuid():N}".Substring(0, 15), baseUnit);
        return await _ingredientDefinitionRepository.InsertAsync(definition, autoSave: true);
    }

    #endregion

    #region Stock Mode (REST-200)

    [Fact]
    public async Task Should_Create_DirectStockLink_Product_When_Fields_Valid()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var category = await CreateTestCategoryAsync();
            var definition = await CreateTestIngredientDefinitionAsync();

            var dto = NewProduct("Cola", "COLA-001", category.Id);
            dto.StockMode = ProductStockMode.DirectStockLink;
            dto.StockIngredientDefinitionId = definition.Id;
            dto.StockQuantity = 1m;
            dto.StockUnitCode = "kg";

            var result = await _productsAppService.CreateAsync(dto);

            result.StockMode.ShouldBe(ProductStockMode.DirectStockLink);
            result.StockIngredientDefinitionId.ShouldBe(definition.Id);
            result.StockIngredientDefinitionName.ShouldBe(definition.Name);
            result.StockQuantity.ShouldBe(1m);
            result.StockUnitCode.ShouldBe("kg");
        });
    }

    [Fact]
    public async Task GetListAsync_Should_Return_DirectStockLink_And_Composite_Costs_For_Current_Branch()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var organizationUnitId = Guid.NewGuid();
            _currentOu.Change(organizationUnitId);
            var category = await CreateTestCategoryAsync();
            var definition = await CreateTestIngredientDefinitionAsync("List Cost Ingredient");
            var stock = new Ingredient(Guid.NewGuid(), definition.Id, unitCost: 20m, currency: "TRY")
            {
                OrganizationUnitId = organizationUnitId
            };
            await _ingredientRepository.InsertAsync(stock, autoSave: true);

            var directStockInput = NewProduct("List Direct Stock", "LIST-DIRECT-001", category.Id);
            directStockInput.StockMode = ProductStockMode.DirectStockLink;
            directStockInput.StockIngredientDefinitionId = definition.Id;
            directStockInput.StockQuantity = 2m;
            directStockInput.StockUnitCode = "kg";
            var directStockProduct = await _productsAppService.CreateAsync(directStockInput);
            var directStockVariant = await _productManager.GetDefaultVariantAsync(directStockProduct.Id);
            await _productManager.SetVariantPriceForChannelAsync(
                directStockVariant.Id, organizationUnitId, salesChannel: null, price: 55m, validateMargin: false);

            var compositeInput = NewProduct("List Composite", "LIST-COMBO-001", category.Id);
            compositeInput.StockMode = ProductStockMode.Composite;
            var compositeProduct = await _productsAppService.CreateAsync(compositeInput);
            var compositeVariant = await _productManager.GetDefaultVariantAsync(compositeProduct.Id);
            await _productVariantsAppService.SetComponentsAsync(compositeVariant.Id, new List<SetProductComponentDto>
            {
                new() { ComponentProductVariantId = directStockVariant.Id, Quantity = 2m }
            });

            var result = await _productsAppService.GetListAsync(new GetProductListInput
            {
                Filter = "List",
                MaxResultCount = 20
            });

            var directStockListItem = result.Items.Single(x => x.Id == directStockProduct.Id);
            directStockListItem.Price.ShouldBe(55m);
            directStockListItem.Cost.ShouldBe(40m);
            result.Items.Single(x => x.Id == compositeProduct.Id).Cost.ShouldBe(80m);
        });
    }

    [Fact]
    public async Task Should_Reject_DirectStockLink_Without_IngredientDefinition()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var category = await CreateTestCategoryAsync();

            var dto = NewProduct("Water", "WATER-001", category.Id);
            dto.StockMode = ProductStockMode.DirectStockLink;
            dto.StockQuantity = 0.5m;
            dto.StockUnitCode = "lt";

            var exception = await Assert.ThrowsAsync<BusinessException>(() => _productsAppService.CreateAsync(dto));

            exception.Code.ShouldBe(ProductErrorCodes.DirectStockLinkRequiresIngredientDefinition);
        });
    }

    [Fact]
    public async Task Should_Reject_DirectStockLink_With_Zero_Quantity()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var category = await CreateTestCategoryAsync();
            var definition = await CreateTestIngredientDefinitionAsync();

            var dto = NewProduct("Water", "WATER-002", category.Id);
            dto.StockMode = ProductStockMode.DirectStockLink;
            dto.StockIngredientDefinitionId = definition.Id;
            dto.StockUnitCode = "kg";
            // StockQuantity bilerek verilmedi (null).

            var exception = await Assert.ThrowsAsync<BusinessException>(() => _productsAppService.CreateAsync(dto));

            exception.Code.ShouldBe(ProductErrorCodes.DirectStockLinkRequiresQuantity);
        });
    }

    [Fact]
    public async Task Should_Reject_DirectStockLink_Without_UnitCode()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var category = await CreateTestCategoryAsync();
            var definition = await CreateTestIngredientDefinitionAsync();

            var dto = NewProduct("Water", "WATER-003", category.Id);
            dto.StockMode = ProductStockMode.DirectStockLink;
            dto.StockIngredientDefinitionId = definition.Id;
            dto.StockQuantity = 0.5m;

            var exception = await Assert.ThrowsAsync<BusinessException>(() => _productsAppService.CreateAsync(dto));

            exception.Code.ShouldBe(ProductErrorCodes.DirectStockLinkRequiresUnitCode);
        });
    }

    /// <summary>bkz. REST-200: link her zaman tek kalemlidir - hedef tanım için tanımsız bir birim kabul edilemez.</summary>
    [Fact]
    public async Task Should_Reject_DirectStockLink_When_UnitCode_Incompatible()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var category = await CreateTestCategoryAsync();
            var definition = await CreateTestIngredientDefinitionAsync(baseUnitCode: "kg");

            var dto = NewProduct("Water", "WATER-004", category.Id);
            dto.StockMode = ProductStockMode.DirectStockLink;
            dto.StockIngredientDefinitionId = definition.Id;
            dto.StockQuantity = 0.5m;
            dto.StockUnitCode = "lt"; // kg tanımı için tanımlı bir dönüşüm yok

            var exception = await Assert.ThrowsAsync<BusinessException>(() => _productsAppService.CreateAsync(dto));

            exception.Code.ShouldBe(ProductErrorCodes.StockUnitIncompatible);
        });
    }

    [Theory]
    [InlineData(ProductStockMode.Recipe)]
    [InlineData(ProductStockMode.None)]
    public async Task Should_Reject_NonDirectStockLink_Mode_With_Stock_Fields_Set(ProductStockMode stockMode)
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var category = await CreateTestCategoryAsync();
            var definition = await CreateTestIngredientDefinitionAsync();

            var dto = NewProduct("Kuver", "KUVER-001", category.Id);
            dto.StockMode = stockMode;
            dto.StockIngredientDefinitionId = definition.Id; // bilerek dolu - reddedilmeli

            var exception = await Assert.ThrowsAsync<BusinessException>(() => _productsAppService.CreateAsync(dto));

            exception.Code.ShouldBe(ProductErrorCodes.NonDirectStockLinkCannotHaveStockFields);
        });
    }

    [Fact]
    public async Task Should_Create_None_Mode_Product_Without_Stock_Fields()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var category = await CreateTestCategoryAsync();

            var dto = NewProduct("Servis Ücreti", "SERVICE-001", category.Id);
            dto.StockMode = ProductStockMode.None;

            var result = await _productsAppService.CreateAsync(dto);

            result.StockMode.ShouldBe(ProductStockMode.None);
            result.StockIngredientDefinitionId.ShouldBeNull();
        });
    }

    #endregion

    #region Tax / KDV (REST-181)

    [Fact]
    public async Task GetEffectiveTaxRateAsync_Should_Prefer_Product_Override_Over_Category_And_Setting()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var category = await CreateTestCategoryAsync();
            category.SetTaxRate(8m);
            await _categoryRepository.UpdateAsync(category, autoSave: true);

            var created = await _productsAppService.CreateAsync(NewProduct("Override Product", "TAXPRI-001", category.Id));
            await _productsAppService.UpdateAsync(created.Id, new UpdateProductDto
            {
                Name = "Override Product",
                CategoryId = category.Id,
                Price = created.Price,
                Unit = "pcs",
                TaxRate = 1m
            });

            var product = await _productRepository.GetAsync(created.Id);
            var effectiveRate = await _productManager.GetEffectiveTaxRateAsync(product);

            effectiveRate.ShouldBe(1m);
        });
    }

    [Fact]
    public async Task GetEffectiveTaxRateAsync_Should_Use_Category_TaxRate_When_Product_Has_No_Override()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var category = await CreateTestCategoryAsync();
            category.SetTaxRate(8m);
            await _categoryRepository.UpdateAsync(category, autoSave: true);

            var created = await _productsAppService.CreateAsync(NewProduct("Category Rate Product", "TAXPRI-002", category.Id));

            var product = await _productRepository.GetAsync(created.Id);
            var effectiveRate = await _productManager.GetEffectiveTaxRateAsync(product);

            effectiveRate.ShouldBe(8m);
        });
    }

    [Fact]
    public async Task GetEffectiveTaxRateAsync_Should_Fall_Back_To_Setting_When_No_Product_Or_Category_Override()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var category = await CreateTestCategoryAsync(); // TaxRate varsayılan olarak null
            var created = await _productsAppService.CreateAsync(NewProduct("Default Rate Product", "TAXPRI-003", category.Id));

            var product = await _productRepository.GetAsync(created.Id);
            var effectiveRate = await _productManager.GetEffectiveTaxRateAsync(product);

            effectiveRate.ShouldBe(10m); // bkz. ProductSettingDefinitionProvider.DefaultTaxRatePercentage defaultValue
        });
    }

    /// <summary>
    /// bkz. REST-181 - bugün canlıda mevcut hatanın regresyon testi: cost NET (100), fiyat artık
    /// BRÜT. Eski (hatalı) hesap (price-cost)/cost brüt 125 için %25 marj bulup asgari %20'yi
    /// YANLIŞLIKLA geçerdi. Doğru hesap net fiyat üzerinden (125/1.10=113.64) yapılınca marj
    /// yalnızca ~%13.6 çıkıyor ve asgari %20'nin ALTINDA kaldığından reddedilmesi gerekiyor.
    /// </summary>
    [Fact]
    public async Task Should_Reject_Price_When_Net_Margin_Insufficient_Even_If_Gross_Margin_Looks_Sufficient()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var ouId = Guid.NewGuid();
            _currentOu.Change(ouId);
            var category = await CreateTestCategoryAsync();
            var created = await _productsAppService.CreateAsync(NewProduct("Tax Margin Product", "TAXMARGIN-001", category.Id, 100m));

            var defaultVariant = await _productManager.GetDefaultVariantAsync(created.Id);
            var link = await _productOrganizationUnitRepository.FirstOrDefaultAsync(
                x => x.ProductVariantId == defaultVariant.Id && x.OrganizationUnitId == ouId);
            link!.UpdateCost(100m, "TRY", Guid.NewGuid(), 1); // NET maliyet
            await _productOrganizationUnitRepository.UpdateAsync(link, autoSave: true);

            var exception = await Assert.ThrowsAsync<BusinessException>(async () =>
            {
                await _productsAppService.UpdateAsync(created.Id, new UpdateProductDto
                {
                    Name = "Tax Margin Product",
                    CategoryId = category.Id,
                    Price = 125m, // brüt - varsayılan %10 KDV ile net 113.64
                    Unit = "pcs"
                });
            });

            exception.Code.ShouldBe(ProductErrorCodes.InsufficientProfitMargin);
        });
    }

    /// <summary>Aynı senaryonun ters ucu: net marj yeterliyse kabul edilmeli.</summary>
    [Fact]
    public async Task Should_Accept_Price_When_Net_Margin_Is_Sufficient()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var ouId = Guid.NewGuid();
            _currentOu.Change(ouId);
            var category = await CreateTestCategoryAsync();
            var created = await _productsAppService.CreateAsync(NewProduct("Tax Margin Product 2", "TAXMARGIN-002", category.Id, 100m));

            var defaultVariant = await _productManager.GetDefaultVariantAsync(created.Id);
            var link = await _productOrganizationUnitRepository.FirstOrDefaultAsync(
                x => x.ProductVariantId == defaultVariant.Id && x.OrganizationUnitId == ouId);
            link!.UpdateCost(100m, "TRY", Guid.NewGuid(), 1);
            await _productOrganizationUnitRepository.UpdateAsync(link, autoSave: true);

            var updated = await _productsAppService.UpdateAsync(created.Id, new UpdateProductDto
            {
                Name = "Tax Margin Product 2",
                CategoryId = category.Id,
                Price = 140m, // brüt - varsayılan %10 KDV ile net 127.27, marj ~%27.3
                Unit = "pcs"
            });

            updated.Price.ShouldBe(140m);
        });
    }

    #endregion
}
