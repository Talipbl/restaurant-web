using Restaurant.Products.Dtos;
using Restaurant.Products.Entities;
using Restaurant.Products.Services;
using Shouldly;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Volo.Abp.Domain.Repositories;
using Xunit;

namespace Restaurant.Products.Tests.ApplicationServices;

/// <summary>
/// bkz. REST-183 - ProductsAppService.GetModifierGroupIdsAsync/SetModifierGroupsAsync: ürüne
/// modifier grubu atama, ProductVariantsAppService.SetOrganizationUnitsAsync testleriyle AYNI
/// diff-based-set desenini doğrular.
/// </summary>
public class ProductModifierGroupAssignment_Tests : ProductIntegrationTestBase
{
    private readonly IProductsAppService _productsAppService;
    private readonly IModifierGroupsAppService _modifierGroupsAppService;
    private readonly IRepository<ProductCategory, Guid> _categoryRepository;

    public ProductModifierGroupAssignment_Tests()
    {
        _productsAppService = GetRequiredService<IProductsAppService>();
        _modifierGroupsAppService = GetRequiredService<IModifierGroupsAppService>();
        _categoryRepository = GetRequiredService<IRepository<ProductCategory, Guid>>();
    }

    private async Task<ProductCategory> CreateTestCategoryAsync()
    {
        var code = $"TEST-CAT-{Guid.NewGuid():N}".Substring(0, 15);
        var category = new ProductCategory(Guid.NewGuid(), "Test Category", code);
        return await _categoryRepository.InsertAsync(category, autoSave: true);
    }

    private async Task<ModifierGroupDto> CreateModifierGroupAsync(string name = "Ekstra Malzemeler")
    {
        return await _modifierGroupsAppService.CreateAsync(new CreateOrUpdateModifierGroupDto
        {
            Name = name,
            Code = $"MG-{Guid.NewGuid():N}".Substring(0, 15),
            SelectionType = 2,
            Options = new List<CreateOrUpdateModifierOptionDto>
            {
                new() { Name = "Seçenek" }
            }
        });
    }

    [Fact]
    public async Task GetModifierGroupIdsAsync_Should_Return_Empty_When_None_Assigned()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var category = await CreateTestCategoryAsync();
            var product = await _productsAppService.CreateAsync(new CreateProductDto
            {
                Name = "Pizza", Code = $"PZ-{Guid.NewGuid():N}".Substring(0, 15), CategoryId = category.Id,
                Price = 100m, Unit = "pcs", Currency = "TRY"
            });

            var ids = await _productsAppService.GetModifierGroupIdsAsync(product.Id);

            ids.ShouldBeEmpty();
        });
    }

    [Fact]
    public async Task SetModifierGroupsAsync_Should_Assign_Given_Groups()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var category = await CreateTestCategoryAsync();
            var product = await _productsAppService.CreateAsync(new CreateProductDto
            {
                Name = "Pizza", Code = $"PZ-{Guid.NewGuid():N}".Substring(0, 15), CategoryId = category.Id,
                Price = 100m, Unit = "pcs", Currency = "TRY"
            });
            var group1 = await CreateModifierGroupAsync("Grup 1");
            var group2 = await CreateModifierGroupAsync("Grup 2");

            await _productsAppService.SetModifierGroupsAsync(product.Id, new List<Guid> { group1.Id, group2.Id });

            var ids = await _productsAppService.GetModifierGroupIdsAsync(product.Id);
            ids.Count.ShouldBe(2);
            ids.ShouldContain(group1.Id);
            ids.ShouldContain(group2.Id);
        });
    }

    [Fact]
    public async Task SetModifierGroupsAsync_Should_Remove_Groups_Not_In_Second_Call()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var category = await CreateTestCategoryAsync();
            var product = await _productsAppService.CreateAsync(new CreateProductDto
            {
                Name = "Pizza", Code = $"PZ-{Guid.NewGuid():N}".Substring(0, 15), CategoryId = category.Id,
                Price = 100m, Unit = "pcs", Currency = "TRY"
            });
            var group1 = await CreateModifierGroupAsync("Grup 1");
            var group2 = await CreateModifierGroupAsync("Grup 2");

            await _productsAppService.SetModifierGroupsAsync(product.Id, new List<Guid> { group1.Id, group2.Id });
            await _productsAppService.SetModifierGroupsAsync(product.Id, new List<Guid> { group2.Id });

            var ids = await _productsAppService.GetModifierGroupIdsAsync(product.Id);
            ids.Count.ShouldBe(1);
            ids.ShouldContain(group2.Id);
            ids.ShouldNotContain(group1.Id);
        });
    }

    [Fact]
    public async Task SetModifierGroupsAsync_Should_Be_Independent_Per_Product()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var category = await CreateTestCategoryAsync();
            var productA = await _productsAppService.CreateAsync(new CreateProductDto
            {
                Name = "Pizza A", Code = $"PZA-{Guid.NewGuid():N}".Substring(0, 15), CategoryId = category.Id,
                Price = 100m, Unit = "pcs", Currency = "TRY"
            });
            var productB = await _productsAppService.CreateAsync(new CreateProductDto
            {
                Name = "Pizza B", Code = $"PZB-{Guid.NewGuid():N}".Substring(0, 15), CategoryId = category.Id,
                Price = 100m, Unit = "pcs", Currency = "TRY"
            });
            var group = await CreateModifierGroupAsync();

            await _productsAppService.SetModifierGroupsAsync(productA.Id, new List<Guid> { group.Id });

            var idsA = await _productsAppService.GetModifierGroupIdsAsync(productA.Id);
            var idsB = await _productsAppService.GetModifierGroupIdsAsync(productB.Id);

            idsA.ShouldContain(group.Id);
            idsB.ShouldBeEmpty();
        });
    }
}
