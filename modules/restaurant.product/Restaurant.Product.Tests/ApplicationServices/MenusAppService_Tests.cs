using Restaurant.Products.Dtos;
using Restaurant.Products.Entities;
using Restaurant.Products.Services;
using Shouldly;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Volo.Abp;
using Xunit;

namespace Restaurant.Products.Tests.ApplicationServices;

/// <summary>bkz. REST-184 - menülerin CRUD'u ve branch/kanal/ürün tam-replace diff davranışı.</summary>
public class MenusAppService_Tests : ProductIntegrationTestBase
{
    private readonly IMenusAppService _menusAppService;
    private readonly IProductsAppService _productsAppService;
    private readonly IProductVariantsAppService _productVariantsAppService;

    public MenusAppService_Tests()
    {
        _menusAppService = GetRequiredService<IMenusAppService>();
        _productsAppService = GetRequiredService<IProductsAppService>();
        _productVariantsAppService = GetRequiredService<IProductVariantsAppService>();
    }

    private static CreateOrUpdateMenuDto NewMenuDto(string name = "Öğle Menüsü", string? code = null)
    {
        return new CreateOrUpdateMenuDto
        {
            Name = name,
            Code = code ?? $"MENU-{Guid.NewGuid():N}".Substring(0, 15)
        };
    }

    private async Task<ProductCategory> CreateTestCategoryAsync()
    {
        var code = $"TEST-CAT-{Guid.NewGuid():N}".Substring(0, 15);
        var category = new ProductCategory(Guid.NewGuid(), "Test Category", code);
        return await GetRequiredService<Volo.Abp.Domain.Repositories.IRepository<ProductCategory, Guid>>().InsertAsync(category, autoSave: true);
    }

    private async Task<Guid> CreateVariantAsync(Guid categoryId, string code)
    {
        var product = await _productsAppService.CreateAsync(new CreateProductDto
        {
            Name = code,
            Code = code,
            CategoryId = categoryId,
            Price = 10m,
            Unit = "pcs",
            Currency = "TRY"
        });

        return (await _productVariantsAppService.GetListAsync(product.Id)).Single().Id;
    }

    [Fact]
    public async Task Should_Create_Menu_With_Default_Schedule()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var created = await _menusAppService.CreateAsync(NewMenuDto());

            created.Name.ShouldBe("Öğle Menüsü");
            created.ApplicableDays.ShouldBe(127); // MenuDaysOfWeek.All
            created.StartTime.ShouldBeNull();
            created.IsActive.ShouldBeTrue();
        });
    }

    [Fact]
    public async Task Should_Throw_When_Creating_With_Duplicate_Code()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var code = $"MENU-DUP-{Guid.NewGuid():N}".Substring(0, 15);
            await _menusAppService.CreateAsync(NewMenuDto(code: code));

            var exception = await Assert.ThrowsAsync<BusinessException>(async () =>
                await _menusAppService.CreateAsync(NewMenuDto(code: code)));

            exception.Code.ShouldBe(ProductErrorCodes.DuplicateMenuCode);
        });
    }

    [Fact]
    public async Task UpdateAsync_Should_Fully_Replace_OrganizationUnits_SalesChannels_And_Items()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var category = await CreateTestCategoryAsync();
            var variant1 = await CreateVariantAsync(category.Id, "MENU-ITEM-001");
            var variant2 = await CreateVariantAsync(category.Id, "MENU-ITEM-002");
            var ou1 = Guid.NewGuid();
            var ou2 = Guid.NewGuid();

            var dto = NewMenuDto();
            dto.OrganizationUnitIds = new List<Guid> { ou1 };
            dto.SalesChannels = new List<int> { 1 };
            dto.ProductVariantIds = new List<Guid> { variant1 };

            var created = await _menusAppService.CreateAsync(dto);
            created.OrganizationUnitIds.ShouldBe(new List<Guid> { ou1 });
            created.SalesChannels.ShouldBe(new List<int> { 1 });
            created.Items.Count.ShouldBe(1);
            created.Items[0].ProductVariantId.ShouldBe(variant1);

            // Tam replace: ou1 kaldırılır, ou2 eklenir; variant1 kaldırılır, variant2 eklenir
            dto.OrganizationUnitIds = new List<Guid> { ou2 };
            dto.SalesChannels = new List<int> { 2, 3 };
            dto.ProductVariantIds = new List<Guid> { variant2 };

            var updated = await _menusAppService.UpdateAsync(created.Id, dto);

            updated.OrganizationUnitIds.ShouldBe(new List<Guid> { ou2 });
            updated.SalesChannels.OrderBy(c => c).ShouldBe(new List<int> { 2, 3 });
            updated.Items.Count.ShouldBe(1);
            updated.Items[0].ProductVariantId.ShouldBe(variant2);
        });
    }

    [Fact]
    public async Task Should_Delete_Menu_And_Its_Items()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var category = await CreateTestCategoryAsync();
            var variant1 = await CreateVariantAsync(category.Id, "MENU-DEL-001");

            var dto = NewMenuDto();
            dto.ProductVariantIds = new List<Guid> { variant1 };
            var created = await _menusAppService.CreateAsync(dto);

            await _menusAppService.DeleteAsync(created.Id);

            var list = await _menusAppService.GetListAsync();
            list.ShouldNotContain(m => m.Id == created.Id);
        });
    }

    [Fact]
    public async Task Should_Activate_And_Deactivate_Menu()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var created = await _menusAppService.CreateAsync(NewMenuDto());

            var deactivated = await _menusAppService.DeactivateAsync(created.Id);
            deactivated.IsActive.ShouldBeFalse();

            var reactivated = await _menusAppService.ActivateAsync(created.Id);
            reactivated.IsActive.ShouldBeTrue();
        });
    }
}
