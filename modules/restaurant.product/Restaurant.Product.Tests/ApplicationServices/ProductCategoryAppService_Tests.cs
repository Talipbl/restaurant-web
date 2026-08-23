using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Restaurant.Products.Dtos;
using Restaurant.Products.Entities;
using Restaurant.Products.Services;
using Shouldly;
using Volo.Abp;
using Volo.Abp.Domain.Entities;
using Volo.Abp.Domain.Repositories;
using Xunit;

namespace Restaurant.Products.Tests.ApplicationServices;

public class ProductCategoryAppService_Tests : ProductIntegrationTestBase
{
    private readonly IProductCategoryAppService _categoryAppService;
    private readonly IRepository<ProductCategory, Guid> _categoryRepository;
    private readonly IRepository<Product, Guid> _productRepository;
    private readonly IRepository<ProductVariant, Guid> _productVariantRepository;

    public ProductCategoryAppService_Tests()
    {
        _categoryAppService = GetRequiredService<IProductCategoryAppService>();
        _categoryRepository = GetRequiredService<IRepository<ProductCategory, Guid>>();
        _productRepository = GetRequiredService<IRepository<Product, Guid>>();
        _productVariantRepository = GetRequiredService<IRepository<ProductVariant, Guid>>();
    }

    #region Create

    [Fact]
    public async Task Should_Create_Category_When_Input_Is_Valid()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var dto = await _categoryAppService.CreateAsync(new CreateProductCategoryDto
            {
                Name = "Pizzas",
                Code = "CAT-PZ",
                Description = "Pizza category",
                DisplayOrder = 1
            });

            dto.ShouldNotBeNull();
            dto.Id.ShouldNotBe(Guid.Empty);
            dto.Name.ShouldBe("Pizzas");
            dto.Code.ShouldBe("CAT-PZ");
            dto.IsActive.ShouldBeTrue();
        });
    }

    [Fact]
    public async Task Should_Throw_When_Creating_Category_With_Duplicate_Code()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            await _categoryAppService.CreateAsync(new CreateProductCategoryDto
            {
                Name = "First",
                Code = "DUP-CAT"
            });

            var exception = await Assert.ThrowsAsync<BusinessException>(async () =>
            {
                await _categoryAppService.CreateAsync(new CreateProductCategoryDto
                {
                    Name = "Second",
                    Code = "DUP-CAT"
                });
            });

            exception.Code.ShouldBe("Product:DuplicateCategoryCode");
        });
    }

    [Fact]
    public async Task Should_Throw_When_Creating_Category_With_NonExistent_Parent()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var exception = await Assert.ThrowsAsync<BusinessException>(async () =>
            {
                await _categoryAppService.CreateAsync(new CreateProductCategoryDto
                {
                    Name = "Orphan",
                    Code = "ORPHAN-CAT",
                    ParentCategoryId = Guid.NewGuid()
                });
            });

            exception.Code.ShouldBe("Product:ParentCategoryNotFound");
        });
    }

    [Fact]
    public async Task Should_Create_SubCategory_With_Valid_Parent()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var parent = await _categoryAppService.CreateAsync(new CreateProductCategoryDto
            {
                Name = "Parent",
                Code = "PARENT-001"
            });

            var child = await _categoryAppService.CreateAsync(new CreateProductCategoryDto
            {
                Name = "Child",
                Code = "CHILD-001",
                ParentCategoryId = parent.Id
            });

            child.ParentCategoryId.ShouldBe(parent.Id);
        });
    }

    #endregion

    #region Get / GetList / Lookup

    [Fact]
    public async Task Should_Get_Category_By_Id_With_Parent_Name_Populated()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var parent = await _categoryAppService.CreateAsync(new CreateProductCategoryDto
            {
                Name = "Beverages",
                Code = "BEV-001"
            });
            var child = await _categoryAppService.CreateAsync(new CreateProductCategoryDto
            {
                Name = "Hot Beverages",
                Code = "BEV-HOT-001",
                ParentCategoryId = parent.Id
            });

            var fetched = await _categoryAppService.GetAsync(child.Id);

            fetched.ParentCategoryId.ShouldBe(parent.Id);
            fetched.ParentCategoryName.ShouldBe(parent.Name);
        });
    }

    [Fact]
    public async Task Should_Throw_EntityNotFoundException_When_Category_Does_Not_Exist()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            // ABP GetAsync generic EntityNotFoundException<TEntity> fırlatır (EntityNotFoundException'dan türer),
            // bu yüzden Assert.ThrowsAsync<T> yerine assignable-type kontrolü kullanılıyor.
            var exception = await Record.ExceptionAsync(async () =>
            {
                await _categoryAppService.GetAsync(Guid.NewGuid());
            });

            exception.ShouldNotBeNull();
            exception.ShouldBeAssignableTo<EntityNotFoundException>();
        });
    }

    [Fact]
    public async Task Should_Filter_List_By_ParentCategoryId()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var parent1 = await _categoryAppService.CreateAsync(new CreateProductCategoryDto { Name = "P1", Code = "FLTP-001" });
            var parent2 = await _categoryAppService.CreateAsync(new CreateProductCategoryDto { Name = "P2", Code = "FLTP-002" });

            var child1 = await _categoryAppService.CreateAsync(new CreateProductCategoryDto { Name = "C1", Code = "FLTC-001", ParentCategoryId = parent1.Id });
            await _categoryAppService.CreateAsync(new CreateProductCategoryDto { Name = "C2", Code = "FLTC-002", ParentCategoryId = parent2.Id });

            var result = await _categoryAppService.GetListAsync(new GetProductCategoryListInput
            {
                ParentCategoryId = parent1.Id
            });

            result.Items.ShouldContain(c => c.Id == child1.Id);
            result.Items.ShouldAllBe(c => c.ParentCategoryId == parent1.Id);
        });
    }

    [Fact]
    public async Task Should_Filter_List_By_IsActive()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var active = await _categoryAppService.CreateAsync(new CreateProductCategoryDto { Name = "Active", Code = "ACTC-001" });
            var inactive = await _categoryAppService.CreateAsync(new CreateProductCategoryDto { Name = "Inactive", Code = "INACTC-001" });
            await _categoryAppService.DeactivateAsync(inactive.Id);

            var result = await _categoryAppService.GetListAsync(new GetProductCategoryListInput { IsActive = true });

            result.Items.ShouldContain(c => c.Id == active.Id);
            result.Items.ShouldNotContain(c => c.Id == inactive.Id);
        });
    }

    [Fact]
    public async Task Should_Get_Lookup_With_Active_Categories_Only()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var active = await _categoryAppService.CreateAsync(new CreateProductCategoryDto { Name = "Lookup Active", Code = "LKPC-001" });
            var inactive = await _categoryAppService.CreateAsync(new CreateProductCategoryDto { Name = "Lookup Inactive", Code = "LKPC-002" });
            await _categoryAppService.DeactivateAsync(inactive.Id);

            var lookup = await _categoryAppService.GetLookupAsync();

            lookup.ShouldContain(c => c.Id == active.Id);
            lookup.ShouldNotContain(c => c.Id == inactive.Id);
        });
    }

    #endregion

    #region Update

    [Fact]
    public async Task Should_Update_Category_Fields()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var category = await _categoryAppService.CreateAsync(new CreateProductCategoryDto { Name = "Original", Code = "UPDC-001" });

            var updated = await _categoryAppService.UpdateAsync(category.Id, new UpdateProductCategoryDto
            {
                Name = "Renamed",
                Description = "New description",
                DisplayOrder = 9
            });

            updated.Name.ShouldBe("Renamed");
            updated.Description.ShouldBe("New description");
            updated.DisplayOrder.ShouldBe(9);
        });
    }

    [Fact]
    public async Task Should_Throw_When_Updating_Category_To_Be_Its_Own_Parent()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var category = await _categoryAppService.CreateAsync(new CreateProductCategoryDto { Name = "Self", Code = "SELFP-001" });

            var exception = await Assert.ThrowsAsync<BusinessException>(async () =>
            {
                await _categoryAppService.UpdateAsync(category.Id, new UpdateProductCategoryDto
                {
                    Name = "Self",
                    ParentCategoryId = category.Id
                });
            });

            exception.Code.ShouldBe("Product:SelfReferencingCategory");
        });
    }

    [Fact]
    public async Task Should_Throw_When_Updating_Category_With_NonExistent_Parent()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var category = await _categoryAppService.CreateAsync(new CreateProductCategoryDto { Name = "Orphan Update", Code = "ORPHU-001" });

            var exception = await Assert.ThrowsAsync<BusinessException>(async () =>
            {
                await _categoryAppService.UpdateAsync(category.Id, new UpdateProductCategoryDto
                {
                    Name = "Orphan Update",
                    ParentCategoryId = Guid.NewGuid()
                });
            });

            exception.Code.ShouldBe("Product:ParentCategoryNotFound");
        });
    }

    #endregion

    #region Delete / Activate / Deactivate

    [Fact]
    public async Task Should_Delete_Category_Without_Children()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var category = await _categoryAppService.CreateAsync(new CreateProductCategoryDto { Name = "Deletable", Code = "DELC-001" });

            await _categoryAppService.DeleteAsync(category.Id);

            var exists = await _categoryRepository.AnyAsync(c => c.Id == category.Id);
            exists.ShouldBeFalse();
        });
    }

    [Fact]
    public async Task Should_Throw_When_Deleting_Category_That_Has_Children()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var parent = await _categoryAppService.CreateAsync(new CreateProductCategoryDto { Name = "Parent With Child", Code = "PWC-001" });
            await _categoryAppService.CreateAsync(new CreateProductCategoryDto { Name = "Child Of PWC", Code = "PWC-CHILD-001", ParentCategoryId = parent.Id });

            var exception = await Assert.ThrowsAsync<BusinessException>(async () =>
            {
                await _categoryAppService.DeleteAsync(parent.Id);
            });

            exception.Code.ShouldBe("Product:CategoryHasChildren");
        });
    }

    [Fact]
    public async Task Should_Activate_And_Deactivate_Category()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var category = await _categoryAppService.CreateAsync(new CreateProductCategoryDto { Name = "Togglable Cat", Code = "TOGC-001" });

            var deactivated = await _categoryAppService.DeactivateAsync(category.Id);
            deactivated.IsActive.ShouldBeFalse();

            var reactivated = await _categoryAppService.ActivateAsync(category.Id);
            reactivated.IsActive.ShouldBeTrue();
        });
    }

    #endregion

    #region GetVariantCategoriesAsync (REST-222)

    [Fact]
    public async Task GetVariantCategoriesAsync_Should_Resolve_Category_Through_Product()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var category = await _categoryAppService.CreateAsync(new CreateProductCategoryDto { Name = "İçecekler", Code = "CAT-DRINK" });

            var product = new Product(Guid.NewGuid(), "Kola", "SKU-KOLA", category.Id);
            await _productRepository.InsertAsync(product, autoSave: true);

            var variant = new ProductVariant(Guid.NewGuid(), product.Id, name: null, code: "VAR-KOLA", price: 50m, unit: "adet", currency: "TRY", isDefault: true);
            await _productVariantRepository.InsertAsync(variant, autoSave: true);

            var result = await _categoryAppService.GetVariantCategoriesAsync(new List<Guid> { variant.Id });

            var item = result.ShouldHaveSingleItem();
            item.ProductVariantId.ShouldBe(variant.Id);
            item.CategoryId.ShouldBe(category.Id);
            item.CategoryName.ShouldBe("İçecekler");
        });
    }

    /// <summary>bkz. VariantDepartmentDto (REST-219) İLE AYNI ilke - istenmeyen bir varyantId için listede satır YOKTUR.</summary>
    [Fact]
    public async Task GetVariantCategoriesAsync_Should_Not_Return_A_Row_For_An_Unknown_Variant()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var result = await _categoryAppService.GetVariantCategoriesAsync(new List<Guid> { Guid.NewGuid() });
            result.ShouldBeEmpty();
        });
    }

    #endregion
}
