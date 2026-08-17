using System;
using System.Linq;
using System.Threading.Tasks;
using Restaurant.Products.Dtos;
using Restaurant.Products.Entities;
using Restaurant.Products.Repositories;
using Restaurant.Products.Services;
using Restaurant.Shared.Data;
using Restaurant.Shared.Organizations;
using Shouldly;
using Volo.Abp;
using Volo.Abp.Data;
using Volo.Abp.Domain.Repositories;
using Xunit;

namespace Restaurant.Products.Tests.ApplicationServices;

/// <summary>
/// bkz. REST-182 - var olan bir ürüne EK varyant eklemek ve varyantları doğrudan variantId
/// üzerinden (varsayılan varyanta çözümleme OLMADAN) yönetmek. ProductsAppService_Tests.cs
/// ile AYNI entegrasyon test deseni (WithUnitOfWorkAsync).
/// </summary>
public class ProductVariantsAppService_Tests : ProductIntegrationTestBase
{
    private readonly IProductsAppService _productsAppService;
    private readonly IProductVariantsAppService _productVariantsAppService;
    private readonly IRepository<ProductCategory, Guid> _categoryRepository;
    private readonly IProductVariantRepository _productVariantRepository;
    private readonly ICurrentOrganizationUnit _currentOu;
    private readonly IDataFilter _dataFilter;

    public ProductVariantsAppService_Tests()
    {
        _productsAppService = GetRequiredService<IProductsAppService>();
        _productVariantsAppService = GetRequiredService<IProductVariantsAppService>();
        _categoryRepository = GetRequiredService<IRepository<ProductCategory, Guid>>();
        _productVariantRepository = GetRequiredService<IProductVariantRepository>();
        _currentOu = GetRequiredService<ICurrentOrganizationUnit>();
        _dataFilter = GetRequiredService<IDataFilter>();
    }

    [Fact]
    public async Task Should_Create_NonDefault_Variant_For_Existing_Product()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var category = await CreateTestCategoryAsync();
            var product = await _productsAppService.CreateAsync(NewProduct("Pizza", "VAR-PZ-001", category.Id));

            var variant = await _productVariantsAppService.CreateAsync(product.Id, new CreateProductVariantDto
            {
                Name = "Large",
                Code = "VAR-PZ-001-L",
                Price = 150m,
                Currency = "TRY",
                Unit = "pcs"
            });

            variant.ShouldNotBeNull();
            variant.ProductId.ShouldBe(product.Id);
            variant.Name.ShouldBe("Large");
            variant.Code.ShouldBe("VAR-PZ-001-L");
            variant.IsDefault.ShouldBeFalse();
            variant.IsActive.ShouldBeTrue();

            var allVariants = await _productVariantsAppService.GetListAsync(product.Id);
            allVariants.Count.ShouldBe(2);
            allVariants.ShouldContain(v => v.Id == variant.Id);
            allVariants.ShouldContain(v => v.IsDefault);
        });
    }

    [Fact]
    public async Task Should_Throw_When_Creating_Variant_With_Duplicate_Code()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var category = await CreateTestCategoryAsync();
            var product = await _productsAppService.CreateAsync(NewProduct("Pizza", "VAR-DUP-001", category.Id));

            var exception = await Assert.ThrowsAsync<BusinessException>(async () =>
            {
                await _productVariantsAppService.CreateAsync(product.Id, new CreateProductVariantDto
                {
                    Code = "VAR-DUP-001", // aynı kod, varsayılan varyantla çakışıyor
                    Price = 50m,
                    Unit = "pcs"
                });
            });

            exception.Code.ShouldBe(ProductErrorCodes.DuplicateVariantCode);
        });
    }

    [Fact]
    public async Task Should_Throw_When_Creating_Variant_For_NonExistent_Product()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var exception = await Record.ExceptionAsync(async () =>
            {
                await _productVariantsAppService.CreateAsync(Guid.NewGuid(), new CreateProductVariantDto
                {
                    Code = "ORPHAN-001",
                    Price = 10m,
                    Unit = "pcs"
                });
            });

            exception.ShouldNotBeNull();
        });
    }

    [Fact]
    public async Task Should_Throw_When_Deleting_The_Last_Remaining_Variant()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var category = await CreateTestCategoryAsync();
            var product = await _productsAppService.CreateAsync(NewProduct("Single Variant", "VAR-LAST-001", category.Id));
            var defaultVariant = (await _productVariantsAppService.GetListAsync(product.Id)).Single();

            var exception = await Assert.ThrowsAsync<BusinessException>(async () =>
            {
                await _productVariantsAppService.DeleteAsync(defaultVariant.Id);
            });

            exception.Code.ShouldBe(ProductErrorCodes.CannotDeleteLastVariant);
        });
    }

    [Fact]
    public async Task Should_Delete_NonDefault_Variant_When_Another_Remains()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var category = await CreateTestCategoryAsync();
            var product = await _productsAppService.CreateAsync(NewProduct("Pizza", "VAR-DEL-001", category.Id));
            var extraVariant = await _productVariantsAppService.CreateAsync(product.Id, new CreateProductVariantDto
            {
                Name = "Large",
                Code = "VAR-DEL-001-L",
                Price = 150m,
                Unit = "pcs"
            });

            await _productVariantsAppService.DeleteAsync(extraVariant.Id);

            var remaining = await _productVariantsAppService.GetListAsync(product.Id);
            remaining.Count.ShouldBe(1);
            remaining.ShouldNotContain(v => v.Id == extraVariant.Id);
        });
    }

    [Fact]
    public async Task Should_Activate_And_Deactivate_Variant()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var category = await CreateTestCategoryAsync();
            var product = await _productsAppService.CreateAsync(NewProduct("Pizza", "VAR-TOG-001", category.Id));
            var variant = await _productVariantsAppService.CreateAsync(product.Id, new CreateProductVariantDto
            {
                Code = "VAR-TOG-001-L",
                Price = 150m,
                Unit = "pcs"
            });

            var deactivated = await _productVariantsAppService.DeactivateAsync(variant.Id);
            deactivated.IsActive.ShouldBeFalse();

            var reactivated = await _productVariantsAppService.ActivateAsync(variant.Id);
            reactivated.IsActive.ShouldBeTrue();
        });
    }

    /// <summary>
    /// Bir varyantın şube açıklığı, AYNI ürünün varsayılan varyantının şube açıklığından
    /// BAĞIMSIZ olmalı - variantId doğrudan kullanılıyor, productId'ye çözümleme YOK.
    /// </summary>
    [Fact]
    public async Task Should_Manage_OrganizationUnits_Independently_Per_Variant()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            using (_dataFilter.Enable<IMultiOrganizationUnit>())
            {
                var ou1 = Guid.NewGuid();
                var ou2 = Guid.NewGuid();
                var category = await CreateTestCategoryAsync();

                _currentOu.Change(ou1);
                var product = await _productsAppService.CreateAsync(NewProduct("Pizza", "VAR-OU-001", category.Id));
                var defaultVariant = (await _productVariantsAppService.GetListAsync(product.Id)).Single();

                var extraVariant = await _productVariantsAppService.CreateAsync(product.Id, new CreateProductVariantDto
                {
                    Code = "VAR-OU-001-L",
                    Price = 150m,
                    Unit = "pcs"
                });

                await _productVariantsAppService.SetOrganizationUnitsAsync(extraVariant.Id, new() { ou2 });

                var extraVariantOus = await _productVariantsAppService.GetOrganizationUnitIdsAsync(extraVariant.Id);
                extraVariantOus.ShouldContain(ou2);

                var defaultVariantOus = await _productVariantsAppService.GetOrganizationUnitIdsAsync(defaultVariant.Id);
                defaultVariantOus.ShouldContain(ou1);
                defaultVariantOus.ShouldNotContain(ou2);
            }
        });
    }

    [Fact]
    public async Task Should_Return_Cost_History_For_Variant_Directly()
    {
        var ouId = Guid.NewGuid();
        Guid variantId = default;

        await WithUnitOfWorkAsync(async () =>
        {
            _currentOu.Change(ouId);
            var category = await CreateTestCategoryAsync();
            var product = await _productsAppService.CreateAsync(NewProduct("Pizza", "VAR-COST-001", category.Id));
            var extraVariant = await _productVariantsAppService.CreateAsync(product.Id, new CreateProductVariantDto
            {
                Code = "VAR-COST-001-L",
                Price = 150m,
                Unit = "pcs"
            });
            variantId = extraVariant.Id;

            var productManager = GetRequiredService<ProductManager>();
            await productManager.UpdateProductCostForOrganizationUnitAsync(variantId, ouId, 40m, "TRY", Guid.NewGuid(), 1);
        });

        await WithUnitOfWorkAsync(async () =>
        {
            _currentOu.Change(ouId);
            var history = await _productVariantsAppService.GetCostHistoryAsync(variantId);

            history.Count.ShouldBe(1);
            history[0].Cost.ShouldBe(40m);
        });
    }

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
}
