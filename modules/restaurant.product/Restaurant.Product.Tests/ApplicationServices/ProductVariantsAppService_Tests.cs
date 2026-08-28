using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Restaurant.Inventory;
using Restaurant.Inventory.Entities;
using Restaurant.Products.Dtos;
using Restaurant.Products.Entities;
using Restaurant.Products.Enums;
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
    private readonly IRepository<IngredientDefinition, Guid> _ingredientDefinitionRepository;
    private readonly IRepository<Ingredient, Guid> _ingredientRepository;
    private readonly IRepository<Department, Guid> _departmentRepository;
    private readonly ICurrentOrganizationUnit _currentOu;
    private readonly IDataFilter _dataFilter;

    public ProductVariantsAppService_Tests()
    {
        _productsAppService = GetRequiredService<IProductsAppService>();
        _productVariantsAppService = GetRequiredService<IProductVariantsAppService>();
        _categoryRepository = GetRequiredService<IRepository<ProductCategory, Guid>>();
        _productVariantRepository = GetRequiredService<IProductVariantRepository>();
        _ingredientDefinitionRepository = GetRequiredService<IRepository<IngredientDefinition, Guid>>();
        _ingredientRepository = GetRequiredService<IRepository<Ingredient, Guid>>();
        _departmentRepository = GetRequiredService<IRepository<Department, Guid>>();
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

    #region Departman (REST-218)

    [Fact]
    public async Task CreateAsync_Should_Set_DepartmentId_When_Valid()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            _currentOu.Change(Guid.NewGuid());
            var department = await CreateTestDepartmentAsync();
            var category = await CreateTestCategoryAsync();
            var product = await _productsAppService.CreateAsync(NewProduct("Kola", "VAR-DEPT-001", category.Id));

            var variant = await _productVariantsAppService.CreateAsync(product.Id, new CreateProductVariantDto
            {
                Code = "VAR-DEPT-001-L",
                Price = 20m,
                Unit = "pcs",
                DepartmentId = department.Id
            });

            variant.DepartmentId.ShouldBe(department.Id);
            variant.DepartmentName.ShouldBe(department.Name);
        });
    }

    [Fact]
    public async Task CreateAsync_Should_Throw_When_DepartmentId_Does_Not_Exist()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var category = await CreateTestCategoryAsync();
            var product = await _productsAppService.CreateAsync(NewProduct("Kola", "VAR-DEPT-002", category.Id));

            var exception = await Assert.ThrowsAsync<BusinessException>(async () =>
            {
                await _productVariantsAppService.CreateAsync(product.Id, new CreateProductVariantDto
                {
                    Code = "VAR-DEPT-002-L",
                    Price = 20m,
                    Unit = "pcs",
                    DepartmentId = Guid.NewGuid()
                });
            });

            exception.Code.ShouldBe(ProductErrorCodes.DepartmentNotFound);
        });
    }

    /// <summary>bkz. REST-218 kabul kriteri - departmanı olmayan varyant "atanmamış" kalır, sessizce bir varsayılana düşmez.</summary>
    [Fact]
    public async Task CreateAsync_Should_Leave_DepartmentId_Null_When_Not_Provided()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var category = await CreateTestCategoryAsync();
            var product = await _productsAppService.CreateAsync(NewProduct("Kola", "VAR-DEPT-003", category.Id));

            var variant = await _productVariantsAppService.CreateAsync(product.Id, new CreateProductVariantDto
            {
                Code = "VAR-DEPT-003-L",
                Price = 20m,
                Unit = "pcs"
            });

            variant.DepartmentId.ShouldBeNull();
        });
    }

    [Fact]
    public async Task UpdateAsync_Should_Clear_DepartmentId_When_Null_Is_Passed()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            _currentOu.Change(Guid.NewGuid());
            var department = await CreateTestDepartmentAsync();
            var category = await CreateTestCategoryAsync();
            var product = await _productsAppService.CreateAsync(NewProduct("Kola", "VAR-DEPT-004", category.Id));

            var variant = await _productVariantsAppService.CreateAsync(product.Id, new CreateProductVariantDto
            {
                Code = "VAR-DEPT-004-L",
                Price = 20m,
                Unit = "pcs",
                DepartmentId = department.Id
            });

            var updated = await _productVariantsAppService.UpdateAsync(variant.Id, new UpdateProductVariantDto
            {
                Name = variant.Name,
                Price = variant.Price,
                Unit = variant.Unit,
                DisplayOrder = variant.DisplayOrder,
                StockMode = variant.StockMode,
                DepartmentId = null
            });

            updated.DepartmentId.ShouldBeNull();
        });
    }

    /// <summary>
    /// bkz. REST-218 kabul kriteri - kombo kendi departmanına yazılır, bileşenlerin
    /// departmanlarından TÜRETİLMEZ (ProductComponent'ler ayrı bir kavramdır).
    /// </summary>
    [Fact]
    public async Task Composite_Variant_Should_Keep_Its_Own_Department_Independent_Of_Components()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            _currentOu.Change(Guid.NewGuid());
            var comboDepartment = await CreateTestDepartmentAsync("Combo Dept");
            var kitchenDepartment = await CreateTestDepartmentAsync("Kitchen Dept");

            var category = await CreateTestCategoryAsync();
            var comboVariantId = await CreateVariantAsync(category.Id, "COMBO-DEPT-001");
            var burgerVariantId = await CreateVariantAsync(category.Id, "COMBO-DEPT-001-BURGER");

            var updatedCombo = await _productVariantsAppService.UpdateAsync(comboVariantId, new UpdateProductVariantDto
            {
                Price = 10m,
                Unit = "pcs",
                DepartmentId = comboDepartment.Id
            });
            await _productVariantsAppService.UpdateAsync(burgerVariantId, new UpdateProductVariantDto
            {
                Price = 10m,
                Unit = "pcs",
                DepartmentId = kitchenDepartment.Id
            });

            await _productVariantsAppService.SetComponentsAsync(comboVariantId, new List<SetProductComponentDto>
            {
                new() { ComponentProductVariantId = burgerVariantId, Quantity = 1m }
            });

            // Kombonun departmanı, bileşenin departmanından TAMAMEN bağımsız kalmalı - SetComponentsAsync
            // hiçbir şekilde DepartmentId'ye dokunmaz.
            updatedCombo.DepartmentId.ShouldBe(comboDepartment.Id);
        });
    }

    #endregion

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

    #region Kombo Bileşenleri (REST-184)

    [Fact]
    public async Task SetComponentsAsync_Should_Save_And_Return_Components()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var category = await CreateTestCategoryAsync();
            var comboVariantId = await CreateVariantAsync(category.Id, "COMBO-001");
            var burgerVariantId = await CreateVariantAsync(category.Id, "COMBO-001-BURGER");
            var friesVariantId = await CreateVariantAsync(category.Id, "COMBO-001-FRIES");

            var saved = await _productVariantsAppService.SetComponentsAsync(comboVariantId, new List<SetProductComponentDto>
            {
                new() { ComponentProductVariantId = burgerVariantId, Quantity = 1m },
                new() { ComponentProductVariantId = friesVariantId, Quantity = 2m }
            });

            saved.Count.ShouldBe(2);

            var fetched = await _productVariantsAppService.GetComponentsAsync(comboVariantId);
            fetched.Count.ShouldBe(2);
            fetched.ShouldContain(c => c.ComponentProductVariantId == burgerVariantId && c.Quantity == 1m);
            fetched.ShouldContain(c => c.ComponentProductVariantId == friesVariantId && c.Quantity == 2m);
        });
    }

    [Fact]
    public async Task GetComponentsAsync_Should_Return_CurrentBranch_ComponentCosts()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var organizationUnitId = Guid.NewGuid();
            _currentOu.Change(organizationUnitId);
            var category = await CreateTestCategoryAsync();
            var comboVariantId = await CreateVariantAsync(category.Id, "COMBO-COST");
            var burgerVariantId = await CreateVariantAsync(category.Id, "COMBO-COST-BURGER");
            var friesVariantId = await CreateVariantAsync(category.Id, "COMBO-COST-FRIES");
            var productManager = GetRequiredService<ProductManager>();

            await productManager.UpdateProductCostForOrganizationUnitAsync(
                burgerVariantId, organizationUnitId, 85m, "TRY", Guid.NewGuid(), 1);
            await productManager.UpdateProductCostForOrganizationUnitAsync(
                friesVariantId, organizationUnitId, 20m, "TRY", Guid.NewGuid(), 1);

            await _productVariantsAppService.SetComponentsAsync(comboVariantId, new List<SetProductComponentDto>
            {
                new() { ComponentProductVariantId = burgerVariantId, Quantity = 1m },
                new() { ComponentProductVariantId = friesVariantId, Quantity = 2m }
            });

            var components = await _productVariantsAppService.GetComponentsAsync(comboVariantId);

            components.Single(c => c.ComponentProductVariantId == burgerVariantId).ComponentCost.ShouldBe(85m);
            components.Single(c => c.ComponentProductVariantId == friesVariantId).ComponentCost.ShouldBe(20m);
            components.ShouldAllBe(c => c.CostCurrency == "TRY");
        });
    }

    [Fact]
    public async Task GetComponentsAsync_Should_Calculate_DirectStockLink_Cost_For_Requested_Branch()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var requestedOrganizationUnitId = Guid.NewGuid();
            _currentOu.Change(Guid.NewGuid()); // Çağrının ambient şubeden değil, parametresinden hesapladığını doğrular.
            var category = await CreateTestCategoryAsync();
            var definition = new IngredientDefinition(
                Guid.NewGuid(), "Kutu İçecek", "COMBO-DRINK", new UnitOfMeasure("pcs", "Adet", UnitType.Count));
            await _ingredientDefinitionRepository.InsertAsync(definition, autoSave: true);

            var stock = new Ingredient(Guid.NewGuid(), definition.Id, unitCost: 18.50m, currency: "TRY")
            {
                OrganizationUnitId = requestedOrganizationUnitId
            };
            await _ingredientRepository.InsertAsync(stock, autoSave: true);

            var directStockProduct = NewProduct("Kutu İçecek", "COMBO-DRINK-PRD", category.Id);
            directStockProduct.StockMode = ProductStockMode.DirectStockLink;
            directStockProduct.StockIngredientDefinitionId = definition.Id;
            directStockProduct.StockQuantity = 1m;
            directStockProduct.StockUnitCode = "pcs";
            var createdDirectStockProduct = await _productsAppService.CreateAsync(directStockProduct);
            var directStockVariantId = (await _productVariantsAppService.GetListAsync(createdDirectStockProduct.Id)).Single().Id;

            var comboVariantId = await CreateVariantAsync(category.Id, "COMBO-DIRECT-COST");
            await _productVariantsAppService.SetComponentsAsync(comboVariantId, new List<SetProductComponentDto>
            {
                new() { ComponentProductVariantId = directStockVariantId, Quantity = 2m }
            });

            var components = await _productVariantsAppService.GetComponentsAsync(comboVariantId, requestedOrganizationUnitId);

            components.Count.ShouldBe(1);
            components[0].ComponentCost.ShouldBe(18.50m);
            components[0].CostCurrency.ShouldBe("TRY");
            (components[0].Quantity * components[0].ComponentCost).ShouldBe(37m);
        });
    }

    [Fact]
    public async Task SetComponentsAsync_Should_Fully_Replace_On_Second_Call()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var category = await CreateTestCategoryAsync();
            var comboVariantId = await CreateVariantAsync(category.Id, "COMBO-002");
            var burgerVariantId = await CreateVariantAsync(category.Id, "COMBO-002-BURGER");
            var friesVariantId = await CreateVariantAsync(category.Id, "COMBO-002-FRIES");
            var colaVariantId = await CreateVariantAsync(category.Id, "COMBO-002-COLA");

            await _productVariantsAppService.SetComponentsAsync(comboVariantId, new List<SetProductComponentDto>
            {
                new() { ComponentProductVariantId = burgerVariantId, Quantity = 1m },
                new() { ComponentProductVariantId = friesVariantId, Quantity = 1m }
            });

            // İkinci çağrı: fries kaldırılır (miktar değişmez), cola eklenir, burger miktarı güncellenir
            var replaced = await _productVariantsAppService.SetComponentsAsync(comboVariantId, new List<SetProductComponentDto>
            {
                new() { ComponentProductVariantId = burgerVariantId, Quantity = 3m },
                new() { ComponentProductVariantId = colaVariantId, Quantity = 1m }
            });

            replaced.Count.ShouldBe(2);
            replaced.ShouldContain(c => c.ComponentProductVariantId == burgerVariantId && c.Quantity == 3m);
            replaced.ShouldContain(c => c.ComponentProductVariantId == colaVariantId);
            replaced.ShouldNotContain(c => c.ComponentProductVariantId == friesVariantId);
        });
    }

    [Fact]
    public async Task SetComponentsAsync_Should_Reject_Direct_Self_Reference()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var category = await CreateTestCategoryAsync();
            var comboVariantId = await CreateVariantAsync(category.Id, "COMBO-SELF");

            var exception = await Assert.ThrowsAsync<BusinessException>(async () =>
                await _productVariantsAppService.SetComponentsAsync(comboVariantId, new List<SetProductComponentDto>
                {
                    new() { ComponentProductVariantId = comboVariantId, Quantity = 1m }
                }));

            exception.Code.ShouldBe(ProductErrorCodes.CircularComponentReference);
        });
    }

    [Fact]
    public async Task SetComponentsAsync_Should_Reject_Transitive_Circular_Reference()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var category = await CreateTestCategoryAsync();
            var variantAId = await CreateVariantAsync(category.Id, "COMBO-CYCLE-A");
            var variantBId = await CreateVariantAsync(category.Id, "COMBO-CYCLE-B");

            // A -> B (geçerli)
            await _productVariantsAppService.SetComponentsAsync(variantAId, new List<SetProductComponentDto>
            {
                new() { ComponentProductVariantId = variantBId, Quantity = 1m }
            });

            // B -> A (A zaten B'yi içeriyor - dairesel)
            var exception = await Assert.ThrowsAsync<BusinessException>(async () =>
                await _productVariantsAppService.SetComponentsAsync(variantBId, new List<SetProductComponentDto>
                {
                    new() { ComponentProductVariantId = variantAId, Quantity = 1m }
                }));

            exception.Code.ShouldBe(ProductErrorCodes.CircularComponentReference);
        });
    }

    [Fact]
    public async Task SetComponentsAsync_Should_Reject_Depth_Exceeded()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var category = await CreateTestCategoryAsync();

            // Zincir: v0 -> v1 -> v2 -> v3 -> v4 -> v5 -> v6 (6 hop/seviye, maxDepth=5'i aşıyor -
            // BFS derinliği "doğrudan çocuk=1" olarak saydığından 7 varyant/6 hop gerekiyor).
            var variantIds = new List<Guid>();
            for (var i = 0; i <= 6; i++)
            {
                variantIds.Add(await CreateVariantAsync(category.Id, $"COMBO-DEEP-{i}"));
            }

            for (var i = 5; i >= 0; i--)
            {
                var current = variantIds[i];
                var next = variantIds[i + 1];

                if (i == 0)
                {
                    var exception = await Assert.ThrowsAsync<BusinessException>(async () =>
                        await _productVariantsAppService.SetComponentsAsync(current, new List<SetProductComponentDto>
                        {
                            new() { ComponentProductVariantId = next, Quantity = 1m }
                        }));

                    exception.Code.ShouldBe(ProductErrorCodes.ComponentDepthExceeded);
                }
                else
                {
                    await _productVariantsAppService.SetComponentsAsync(current, new List<SetProductComponentDto>
                    {
                        new() { ComponentProductVariantId = next, Quantity = 1m }
                    });
                }
            }
        });
    }

    private async Task<Guid> CreateVariantAsync(Guid categoryId, string code)
    {
        var product = await _productsAppService.CreateAsync(NewProduct(code, code, categoryId));
        return (await _productVariantsAppService.GetListAsync(product.Id)).Single().Id;
    }

    #endregion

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

    /// <summary>bkz. REST-218 - çağıran taraf ÖNCEDEN _currentOu.Change ile bir OU seçmiş olmalı.</summary>
    private async Task<Department> CreateTestDepartmentAsync(string name = "Test Department")
    {
        var department = new Department(Guid.NewGuid(), _currentOu.Id!.Value, name);
        return await _departmentRepository.InsertAsync(department, autoSave: true);
    }
}
