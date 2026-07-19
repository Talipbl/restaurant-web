using System;
using System.Linq;
using System.Threading.Tasks;
using Restaurant.Products.Dtos;
using Restaurant.Products.Entities;
using Restaurant.Products.Services;
using Restaurant.Shared.Data;
using Restaurant.Shared.Organizations;
using Shouldly;
using Volo.Abp;
using Volo.Abp.Data;
using Volo.Abp.Domain.Entities;
using Volo.Abp.Domain.Repositories;
using Xunit;

namespace Restaurant.Products.Tests.ApplicationServices;

public class ProductsAppService_Tests : ProductIntegrationTestBase
{
    private readonly IProductsAppService _productsAppService;
    private readonly IRepository<Product, Guid> _productRepository;
    private readonly IRepository<ProductCategory, Guid> _categoryRepository;
    private readonly ICurrentOrganizationUnit _currentOu;
    private readonly IDataFilter _dataFilter;

    public ProductsAppService_Tests()
    {
        _productsAppService = GetRequiredService<IProductsAppService>();
        _productRepository = GetRequiredService<IRepository<Product, Guid>>();
        _categoryRepository = GetRequiredService<IRepository<ProductCategory, Guid>>();
        _currentOu = GetRequiredService<ICurrentOrganizationUnit>();
        _dataFilter = GetRequiredService<IDataFilter>();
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
            dto.OrganizationUnitId.ShouldBe(ouId);
            dto.CategoryId.ShouldBe(category.Id);
            dto.CategoryName.ShouldBe(category.Name);
            dto.IsActive.ShouldBeTrue();
            dto.IsAvailableInMenu.ShouldBeTrue();
        });
    }

    [Fact]
    public async Task Should_Throw_When_Creating_Product_Without_Current_OrganizationUnit_Selected()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            _currentOu.Change(null);
            var category = await CreateTestCategoryAsync();

            var exception = await Assert.ThrowsAsync<BusinessException>(async () =>
            {
                await _productsAppService.CreateAsync(new CreateProductDto
                {
                    Name = "No OU Product",
                    Code = "NOOU-001",
                    CategoryId = category.Id,
                    Price = 10m
                });
            });

            exception.Code.ShouldBe("Shared:OrganizationUnit:CurrentNotSelected");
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
                CategoryId = category1.Id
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
                CategoryId = category.Id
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
                CategoryId = category.Id,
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

            lookup.ShouldContain(p => p.Id == active.Id);
            lookup.ShouldNotContain(p => p.Id == inactive.Id);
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
    /// ProductManager.UpdateProductPriceAsync kar marjı doğrulaması yapıyor, ancak
    /// ProductsAppService.UpdateAsync bu metodu çağırmıyor; doğrudan SetPrice çağırıyor.
    /// Bu test bu bypass'ı belgeliyor ve şu anki kodda BAŞARISIZ olması bekleniyor:
    /// margin doğrulaması hiç tetiklenmediği için exception fırlatılmıyor.
    /// Fix sonrasında bu test yeşile dönmeli.
    /// </summary>
    [Fact]
    public async Task Should_Enforce_Minimum_Profit_Margin_When_Updating_Price()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            _currentOu.Change(Guid.NewGuid());
            var category = await CreateTestCategoryAsync();
            var created = await _productsAppService.CreateAsync(NewProduct("Margin Product", "MARGIN-001", category.Id, 100m));

            var product = await _productRepository.GetAsync(created.Id);
            product.UpdateCost(90m); // %20 altında marj gerektirecek bir maliyet
            await _productRepository.UpdateAsync(product, autoSave: true);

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

    #endregion

    #region Organization Unit isolation

    /// <summary>
    /// İzolasyon, ProductsAppService'te değil, production'daki WebDbContext ile birebir aynı
    /// mantığı kullanan ProductTestDbContext'teki global query filter'da (bkz.
    /// OrganizationUnitFilteredDbContext) sağlanıyor. IMultiOrganizationUnit filtresi bu modül
    /// testlerinde varsayılan kapalı (ConfigureOrganizationUnitDataFilter), bu yüzden burada
    /// açıkça devreye alınıyor - tıpkı production'da middleware'in yaptığı gibi.
    /// </summary>
    [Fact]
    public async Task Should_Not_List_Products_Belonging_To_Other_OrganizationUnit()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            using (_dataFilter.Enable<IMultiOrganizationUnit>())
            {
                var ou1 = Guid.NewGuid();
                var ou2 = Guid.NewGuid();
                var category = await CreateTestCategoryAsync();

                _currentOu.Change(ou1);
                var ou1Product = await _productsAppService.CreateAsync(NewProduct("OU1 Product", "OU1-001", category.Id));

                _currentOu.Change(ou2);
                var ou2Product = await _productsAppService.CreateAsync(NewProduct("OU2 Product", "OU2-001", category.Id));

                _currentOu.Change(ou1);
                var result = await _productsAppService.GetListAsync(new GetProductListInput());

                result.Items.ShouldContain(p => p.Id == ou1Product.Id);
                result.Items.ShouldNotContain(p => p.Id == ou2Product.Id);
            }
        });
    }

    /// <summary>
    /// ProductTestDbContext'teki global query filter, farklı bir OU'ya ait ürünü sorgu
    /// sonucundan tamamen çıkarır; repository.GetAsync bu durumda EntityNotFoundException fırlatır.
    /// </summary>
    [Fact]
    public async Task Should_Not_Get_Product_Belonging_To_Other_OrganizationUnit()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            using (_dataFilter.Enable<IMultiOrganizationUnit>())
            {
                var ou1 = Guid.NewGuid();
                var ou2 = Guid.NewGuid();
                var category = await CreateTestCategoryAsync();

                _currentOu.Change(ou2);
                var otherOuProduct = await _productsAppService.CreateAsync(NewProduct("Foreign Product", "FOREIGN-001", category.Id));

                _currentOu.Change(ou1);

                var exception = await Record.ExceptionAsync(async () =>
                {
                    await _productsAppService.GetAsync(otherOuProduct.Id);
                });

                exception.ShouldNotBeNull();
                exception.ShouldBeAssignableTo<EntityNotFoundException>();
            }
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

    #endregion
}
