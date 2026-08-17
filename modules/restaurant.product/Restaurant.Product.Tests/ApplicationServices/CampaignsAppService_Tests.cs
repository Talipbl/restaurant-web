using Restaurant.Products.Dtos;
using Restaurant.Products.Entities;
using Restaurant.Products.Enums;
using Restaurant.Products.Services;
using Shouldly;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Volo.Abp;
using Xunit;

namespace Restaurant.Products.Tests.ApplicationServices;

/// <summary>bkz. REST-185 - kampanyaların CRUD'u ve branch/kanal/ürün/kategori/menü tam-replace diff davranışı.</summary>
public class CampaignsAppService_Tests : ProductIntegrationTestBase
{
    private readonly ICampaignsAppService _campaignsAppService;
    private readonly IMenusAppService _menusAppService;
    private readonly IProductsAppService _productsAppService;
    private readonly IProductVariantsAppService _productVariantsAppService;

    public CampaignsAppService_Tests()
    {
        _campaignsAppService = GetRequiredService<ICampaignsAppService>();
        _menusAppService = GetRequiredService<IMenusAppService>();
        _productsAppService = GetRequiredService<IProductsAppService>();
        _productVariantsAppService = GetRequiredService<IProductVariantsAppService>();
    }

    private static CreateOrUpdateCampaignDto NewCampaignDto(string name = "Öğle Kampanyası", string? code = null)
    {
        return new CreateOrUpdateCampaignDto
        {
            Name = name,
            Code = code ?? $"CAMP-{Guid.NewGuid():N}".Substring(0, 15),
            DiscountType = (int)CampaignDiscountType.Percentage,
            DiscountValue = 10m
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
    public async Task Should_Create_Campaign_With_Default_Schedule_And_Unrestricted_Scope()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var created = await _campaignsAppService.CreateAsync(NewCampaignDto());

            created.Name.ShouldBe("Öğle Kampanyası");
            created.DiscountType.ShouldBe((int)CampaignDiscountType.Percentage);
            created.DiscountValue.ShouldBe(10m);
            created.ApplicableDays.ShouldBe(127); // MenuDaysOfWeek.All
            created.StartTime.ShouldBeNull();
            created.IsActive.ShouldBeTrue();
            created.OrganizationUnitIds.ShouldBeEmpty();
            created.ProductVariantIds.ShouldBeEmpty();
        });
    }

    [Fact]
    public async Task Should_Throw_When_Creating_With_Duplicate_Code()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var code = $"CAMP-DUP-{Guid.NewGuid():N}".Substring(0, 15);
            await _campaignsAppService.CreateAsync(NewCampaignDto(code: code));

            var exception = await Assert.ThrowsAsync<BusinessException>(async () =>
                await _campaignsAppService.CreateAsync(NewCampaignDto(code: code)));

            exception.Code.ShouldBe(ProductErrorCodes.DuplicateCampaignCode);
        });
    }

    [Fact]
    public async Task Should_Throw_When_Discount_Value_Is_Invalid_For_Discount_Type()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var dto = NewCampaignDto();
            dto.DiscountType = (int)CampaignDiscountType.Percentage;
            dto.DiscountValue = 150m;

            var exception = await Assert.ThrowsAsync<BusinessException>(async () =>
                await _campaignsAppService.CreateAsync(dto));

            exception.Code.ShouldBe(ProductErrorCodes.InvalidCampaignDiscountValue);
        });
    }

    [Fact]
    public async Task UpdateAsync_Should_Fully_Replace_All_Scope_Dimensions()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var category1 = await CreateTestCategoryAsync();
            var category2 = await CreateTestCategoryAsync();
            var variant1 = await CreateVariantAsync(category1.Id, "CAMP-ITEM-001");
            var variant2 = await CreateVariantAsync(category1.Id, "CAMP-ITEM-002");
            var menu1 = await _menusAppService.CreateAsync(new CreateOrUpdateMenuDto { Name = "Menu 1", Code = $"MENU-{Guid.NewGuid():N}".Substring(0, 15) });
            var menu2 = await _menusAppService.CreateAsync(new CreateOrUpdateMenuDto { Name = "Menu 2", Code = $"MENU-{Guid.NewGuid():N}".Substring(0, 15) });
            var ou1 = Guid.NewGuid();
            var ou2 = Guid.NewGuid();

            var dto = NewCampaignDto();
            dto.OrganizationUnitIds = new List<Guid> { ou1 };
            dto.SalesChannels = new List<int> { 1 };
            dto.ProductVariantIds = new List<Guid> { variant1 };
            dto.CategoryIds = new List<Guid> { category1.Id };
            dto.MenuIds = new List<Guid> { menu1.Id };

            var created = await _campaignsAppService.CreateAsync(dto);
            created.OrganizationUnitIds.ShouldBe(new List<Guid> { ou1 });
            created.ProductVariantIds.ShouldBe(new List<Guid> { variant1 });
            created.CategoryIds.ShouldBe(new List<Guid> { category1.Id });
            created.MenuIds.ShouldBe(new List<Guid> { menu1.Id });

            // Tam replace: hepsi değiştirilir.
            dto.OrganizationUnitIds = new List<Guid> { ou2 };
            dto.SalesChannels = new List<int> { 2, 3 };
            dto.ProductVariantIds = new List<Guid> { variant2 };
            dto.CategoryIds = new List<Guid> { category2.Id };
            dto.MenuIds = new List<Guid> { menu2.Id };

            var updated = await _campaignsAppService.UpdateAsync(created.Id, dto);

            updated.OrganizationUnitIds.ShouldBe(new List<Guid> { ou2 });
            updated.SalesChannels.OrderBy(c => c).ShouldBe(new List<int> { 2, 3 });
            updated.ProductVariantIds.ShouldBe(new List<Guid> { variant2 });
            updated.CategoryIds.ShouldBe(new List<Guid> { category2.Id });
            updated.MenuIds.ShouldBe(new List<Guid> { menu2.Id });
        });
    }

    [Fact]
    public async Task Should_Delete_Campaign()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var created = await _campaignsAppService.CreateAsync(NewCampaignDto());

            await _campaignsAppService.DeleteAsync(created.Id);

            var list = await _campaignsAppService.GetListAsync();
            list.ShouldNotContain(c => c.Id == created.Id);
        });
    }

    [Fact]
    public async Task Should_Activate_And_Deactivate_Campaign()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var created = await _campaignsAppService.CreateAsync(NewCampaignDto());

            var deactivated = await _campaignsAppService.DeactivateAsync(created.Id);
            deactivated.IsActive.ShouldBeFalse();

            var reactivated = await _campaignsAppService.ActivateAsync(created.Id);
            reactivated.IsActive.ShouldBeTrue();
        });
    }
}
