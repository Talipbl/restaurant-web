using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Restaurant.Inventory.Dtos.ProductionOrderDtos;
using Restaurant.Inventory.EventHandlers;
using Restaurant.Inventory.Entities;
using Restaurant.Inventory.Services;
using Restaurant.Inventory.Tests.Fakes;
using Restaurant.Order.Etos;
using Restaurant.Products.Entities;
using Restaurant.Recipes;
using Restaurant.Shared.Data;
using Shouldly;
using Volo.Abp;
using Volo.Abp.Domain.Repositories;
using Volo.Abp.Identity;
using Xunit;

namespace Restaurant.Inventory.Tests.ApplicationServices;

/// <summary>
/// ProductionOrderAppService (bkz. REST-175): fire-brütlenmiş bileşen tüketimi, gerçek maliyetten
/// ağırlıklı ortalama ile güncellenen ara ürün birim maliyeti ve üretim verimi kaybı (teorik -
/// fiili fark) davranışlarını doğrular. Ayrıca ÇİFT DÜŞÜM regresyon testi: üretilen ara ürün
/// başka bir reçetede stoklanan alt reçete olarak satıldığında, bileşenlerin İKİNCİ KEZ
/// düşmediğini kanıtlar (bkz. OrderLineFiredEventHandler_Tests - REST-174).
/// </summary>
public class ProductionOrderAppService_Tests : InventoryIntegrationTestBase
{
    private readonly IProductionOrderAppService _productionOrderAppService;
    private readonly OrderLineFiredEventHandler _orderLineFiredEventHandler;
    private readonly IRepository<Recipe, Guid> _recipeRepository;
    private readonly IRepository<IngredientDefinition, Guid> _definitionRepository;
    private readonly IRepository<Ingredient, Guid> _ingredientRepository;
    private readonly IRepository<OrganizationUnit, Guid> _organizationUnitRepository;
    private readonly IRepository<Product, Guid> _productRepository;
    private readonly IRepository<ProductVariant, Guid> _productVariantRepository;
    private readonly ICurrentOrganizationUnit _currentOu;

    private readonly OrganizationUnit _branch;

    private static int _nextOuCode = 9000;

    public ProductionOrderAppService_Tests()
    {
        _productionOrderAppService = GetRequiredService<IProductionOrderAppService>();
        _orderLineFiredEventHandler = GetRequiredService<OrderLineFiredEventHandler>();
        _recipeRepository = GetRequiredService<IRepository<Recipe, Guid>>();
        _definitionRepository = GetRequiredService<IRepository<IngredientDefinition, Guid>>();
        _ingredientRepository = GetRequiredService<IRepository<Ingredient, Guid>>();
        _organizationUnitRepository = GetRequiredService<IRepository<OrganizationUnit, Guid>>();
        _productRepository = GetRequiredService<IRepository<Product, Guid>>();
        _productVariantRepository = GetRequiredService<IRepository<ProductVariant, Guid>>();
        _currentOu = GetRequiredService<ICurrentOrganizationUnit>();

        _branch = new OrganizationUnit(Guid.NewGuid(), "Production Test Branch");
        typeof(OrganizationUnit).GetProperty(nameof(OrganizationUnit.Code))!.SetValue(_branch, (_nextOuCode++).ToString());
        _organizationUnitRepository.InsertAsync(_branch, autoSave: true).GetAwaiter().GetResult();

        _currentOu.Change(_branch.Id);
    }

    #region Helpers

    private async Task<IngredientDefinition> CreateDefinitionAsync()
    {
        var baseUnit = new UnitOfMeasure("kg", "Kilogram", UnitType.Weight);
        var definition = new IngredientDefinition(
            Guid.NewGuid(), $"Ingredient-{Guid.NewGuid():N}", $"ING-{Guid.NewGuid():N}".Substring(0, 15), baseUnit);
        return await _definitionRepository.InsertAsync(definition, autoSave: true);
    }

    /// <summary>bkz. REST-201/203: ProductConsumptionResolver gerçek bir ProductVariant satırı üzerinden StockMode okuyor.</summary>
    private async Task<Guid> CreateProductAsync()
    {
        var product = new Product(
            Guid.NewGuid(), $"Product-{Guid.NewGuid():N}", $"PRD-{Guid.NewGuid():N}".Substring(0, 15),
            Guid.NewGuid());
        await _productRepository.InsertAsync(product, autoSave: true);

        var variant = new ProductVariant(
            Guid.NewGuid(), product.Id, name: null,
            $"VAR-{Guid.NewGuid():N}".Substring(0, 15),
            price: 10m, unit: "pcs", currency: "TRY", isDefault: true);
        await _productVariantRepository.InsertAsync(variant, autoSave: true);
        return variant.Id;
    }

    private async Task<Ingredient> CreateStockAsync(Guid definitionId, decimal initialStock, decimal unitCost, decimal wasteRate = 0)
    {
        var ingredient = new Ingredient(Guid.NewGuid(), definitionId, unitCost, "TRY", wasteRate)
        {
            OrganizationUnitId = _branch.Id
        };

        if (initialStock != 0)
        {
            ingredient.AdjustStock(initialStock, "seed", allowNegative: true);
        }

        return await _ingredientRepository.InsertAsync(ingredient, autoSave: true);
    }

    /// <summary>portionSize=1, portionUnit="kg" - tek bir bileşenli, stoklanan (üretilebilir) reçete.</summary>
    private async Task<Recipe> CreateProducibleRecipeAsync(Guid componentDefinitionId, decimal quantityPerPortion, Guid outputDefinitionId)
    {
        // bkz. REST-202: çıktısı ara ürün olan bir reçete aynı anda Product çıktısına sahip OLAMAZ.
        var recipe = new Recipe(Guid.NewGuid(), outputProductVariantId: null, portionSize: 1, portionUnit: "kg");
        recipe.AddItem(componentDefinitionId, quantityPerPortion, "kg");
        recipe.SetOutputIngredientDefinition(outputDefinitionId);
        return await _recipeRepository.InsertAsync(recipe, autoSave: true);
    }

    private Task<Ingredient> GetIngredientAsync(Guid definitionId)
    {
        return _ingredientRepository.FirstOrDefaultAsync(i => i.IngredientDefinitionId == definitionId && i.OrganizationUnitId == _branch.Id)!;
    }

    #endregion

    [Fact]
    public async Task CreateAsync_Should_Gross_Component_Consumption_By_WasteRate_Based_On_Target_Quantity()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            // %50 fire -> yieldFactor=0.5 -> brüt = net / 0.5 = net * 2.
            var tomato = await CreateDefinitionAsync();
            await CreateStockAsync(tomato.Id, initialStock: 100, unitCost: 10m, wasteRate: 50m);

            var sauceOutput = await CreateDefinitionAsync();
            await CreateStockAsync(sauceOutput.Id, initialStock: 0, unitCost: 0m);

            // 1kg tomato NET / porsiyon; target=10 -> net=10kg, brüt=20kg.
            var recipe = await CreateProducibleRecipeAsync(tomato.Id, quantityPerPortion: 1m, sauceOutput.Id);

            var result = await _productionOrderAppService.CreateAsync(new CreateProductionOrderDto
            {
                RecipeId = recipe.Id,
                TargetQuantity = 10m,
                ActualQuantity = 10m
            });

            var tomatoStock = await GetIngredientAsync(tomato.Id);
            tomatoStock.CurrentStock.ShouldBe(80m); // 100 - 20 (brüt)

            var line = result.Lines.Single();
            line.NetQuantity.ShouldBe(10m);
            line.WasteRate.ShouldBe(50m);
            line.GrossQuantity.ShouldBe(20m);
            line.TotalCost.ShouldBe(200m); // 20kg * 10 TRY/kg
        });
    }

    [Fact]
    public async Task CreateAsync_Should_Add_Only_Actual_Quantity_To_Output_And_Record_Yield_Loss_And_WeightedAverageCost()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var tomato = await CreateDefinitionAsync();
            await CreateStockAsync(tomato.Id, initialStock: 100, unitCost: 10m, wasteRate: 50m);

            var sauceOutput = await CreateDefinitionAsync();
            await CreateStockAsync(sauceOutput.Id, initialStock: 0, unitCost: 0m);

            var recipe = await CreateProducibleRecipeAsync(tomato.Id, quantityPerPortion: 1m, sauceOutput.Id);

            // target=10 (net=10kg tomato, brüt=20kg, bileşen maliyeti=200 TRY) ama fiilen 8kg çıktı.
            var result = await _productionOrderAppService.CreateAsync(new CreateProductionOrderDto
            {
                RecipeId = recipe.Id,
                TargetQuantity = 10m,
                ActualQuantity = 8m
            });

            result.YieldLossQuantity.ShouldBe(2m); // 10 - 8
            result.UnitCost.ShouldBe(25m); // 200 / 8
            result.TotalComponentCost.ShouldBe(200m);

            var sauceStock = await GetIngredientAsync(sauceOutput.Id);
            sauceStock.CurrentStock.ShouldBe(8m); // TARGET değil, FİİLİ miktar stoğa girdi
            sauceStock.UnitCost.ShouldBe(25m); // 0 stoktan başladığından ağırlıklı ortalama = doğrudan yeni maliyet
        });
    }

    [Fact]
    public async Task CreateAsync_Should_Reject_When_Recipe_Has_No_Output_Ingredient_Definition()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var tomato = await CreateDefinitionAsync();
            await CreateStockAsync(tomato.Id, initialStock: 100, unitCost: 10m);

            var recipe = new Recipe(Guid.NewGuid(), Guid.NewGuid(), portionSize: 1, portionUnit: "kg");
            recipe.AddItem(tomato.Id, 1m, "kg");
            // OutputIngredientDefinitionId BİLEREK set edilmedi (phantom-only reçete).
            await _recipeRepository.InsertAsync(recipe, autoSave: true);

            var exception = await Record.ExceptionAsync(() => _productionOrderAppService.CreateAsync(new CreateProductionOrderDto
            {
                RecipeId = recipe.Id,
                TargetQuantity = 1m,
                ActualQuantity = 1m
            }));

            exception.ShouldNotBeNull();
            exception.ShouldBeOfType<BusinessException>();
            ((BusinessException)exception).Code.ShouldBe(InventoryErrorCodes.RecipeNotStockTracked);
        });
    }

    /// <summary>Bileşenlerden biri yetersizse HİÇBİRİ düşülmemeli (hepsi ya da hiçbiri) - GoodsReceipt/OrderLine ile aynı ilke.</summary>
    [Fact]
    public async Task CreateAsync_Should_Not_Consume_Any_Component_When_One_Is_Insufficient()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var sufficientDefinition = await CreateDefinitionAsync();
            await CreateStockAsync(sufficientDefinition.Id, initialStock: 100, unitCost: 5m);

            var insufficientDefinition = await CreateDefinitionAsync();
            await CreateStockAsync(insufficientDefinition.Id, initialStock: 1, unitCost: 5m);

            var output = await CreateDefinitionAsync();
            await CreateStockAsync(output.Id, initialStock: 0, unitCost: 0m);

            var recipe = new Recipe(Guid.NewGuid(), outputProductVariantId: null, portionSize: 1, portionUnit: "kg");
            recipe.AddItem(sufficientDefinition.Id, 1m, "kg");
            recipe.AddItem(insufficientDefinition.Id, 5m, "kg"); // 5kg net, stokta yalnızca 1kg var
            recipe.SetOutputIngredientDefinition(output.Id);
            await _recipeRepository.InsertAsync(recipe, autoSave: true);

            var exception = await Record.ExceptionAsync(() => _productionOrderAppService.CreateAsync(new CreateProductionOrderDto
            {
                RecipeId = recipe.Id,
                TargetQuantity = 1m,
                ActualQuantity = 1m
            }));

            exception.ShouldNotBeNull();
            exception.ShouldBeOfType<BusinessException>();

            var sufficientStock = await GetIngredientAsync(sufficientDefinition.Id);
            sufficientStock.CurrentStock.ShouldBe(100m); // hiç dokunulmamalı
        });
    }

    /// <summary>
    /// bkz. REST-341 (spec 0003, CB-4a) - bulut, kutunun onayladığı üretimi replay ederken kendi
    /// (ayrışmış) bakiyesi yetmese de kabul eder; bileşen eksiye düşer. Eksi stok ayarı kapalı.
    /// </summary>
    [Fact]
    public async Task CreateAsync_Should_Accept_Insufficient_Component_During_Replay()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var component = await CreateDefinitionAsync();
            await CreateStockAsync(component.Id, initialStock: 1, unitCost: 5m);
            var output = await CreateDefinitionAsync();
            await CreateStockAsync(output.Id, initialStock: 0, unitCost: 0m);
            var recipe = await CreateProducibleRecipeAsync(component.Id, quantityPerPortion: 5m, output.Id);

            var source = System.Text.Json.JsonSerializer.SerializeToElement(new { productionNumber = "PRD-REPLAY-0001" });
            using (GetRequiredService<Restaurant.Shared.Sync.IReplayContext>().Change(
                       new Restaurant.Shared.Sync.ReplayOperation(Guid.NewGuid(), Guid.NewGuid(), DateTime.Now, source)))
            {
                await _productionOrderAppService.CreateAsync(new CreateProductionOrderDto
                {
                    RecipeId = recipe.Id,
                    TargetQuantity = 1m,
                    ActualQuantity = 1m
                });
            }

            (await GetIngredientAsync(component.Id)).CurrentStock.ShouldBe(-4m);
        });
    }

    /// <summary>
    /// ÇİFT DÜŞÜM REGRESYONU (REST-174/175): bir ara ürün üretilip stoğa girdikten sonra, onu
    /// stoklanan alt reçete olarak kullanan bir ürün satıldığında yalnızca ara ürünün KENDİ stoğu
    /// düşmeli - üretimde tüketilen bileşenler (domates) satışta İKİNCİ KEZ düşmemeli.
    /// </summary>
    [Fact]
    public async Task Sale_After_Production_Should_Only_Consume_Intermediate_Stock_Not_Components_Again()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var tomato = await CreateDefinitionAsync();
            await CreateStockAsync(tomato.Id, initialStock: 100, unitCost: 10m);

            var sauceOutput = await CreateDefinitionAsync();
            await CreateStockAsync(sauceOutput.Id, initialStock: 0, unitCost: 0m);

            // Sos reçetesi: üretilebilir (OutputIngredientDefinitionId dolu), 1kg tomato/porsiyon.
            var sauceRecipe = await CreateProducibleRecipeAsync(tomato.Id, quantityPerPortion: 1m, sauceOutput.Id);

            // 10 kg sos üret -> 10kg tomato düşer, sos stoğu 10kg olur.
            await _productionOrderAppService.CreateAsync(new CreateProductionOrderDto
            {
                RecipeId = sauceRecipe.Id,
                TargetQuantity = 10m,
                ActualQuantity = 10m
            });

            var tomatoAfterProduction = await GetIngredientAsync(tomato.Id);
            tomatoAfterProduction.CurrentStock.ShouldBe(90m); // 100 - 10

            // Pizza reçetesi: sosu STOKLANAN alt reçete olarak kullanır (bkz. REST-174).
            var pizzaProductId = await CreateProductAsync();
            var pizzaRecipe = new Recipe(Guid.NewGuid(), pizzaProductId, portionSize: 1);
            // bkz. REST-202: stoklanan/phantom ayrımı artık sauceRecipe'nin KENDİ
            // OutputIngredientDefinitionId'sinden türetiliyor (CreateProducibleRecipeAsync zaten ayarladı).
            pizzaRecipe.AddSubRecipe(sauceRecipe.Id, quantity: 2m);
            await _recipeRepository.InsertAsync(pizzaRecipe, autoSave: true);

            var eventData = new OrderLineFiredEto
            {
                OrderId = Guid.NewGuid(),
                OrganizationUnitId = _branch.Id,
                OrderNumber = "TEST-0001",
                FiredAt = DateTime.Now,
                Lines = new List<FiredOrderLineEto>
                {
                    new() { OrderLineId = 1, ProductVariantId = pizzaProductId, Quantity = 1m } // 1 pizza * 2kg sos
                }
            };

            await _orderLineFiredEventHandler.HandleEventAsync(eventData);

            var tomatoAfterSale = await GetIngredientAsync(tomato.Id);
            var sauceAfterSale = await GetIngredientAsync(sauceOutput.Id);

            tomatoAfterSale.CurrentStock.ShouldBe(90m); // DEĞİŞMEDİ - bileşen ikinci kez düşmedi
            sauceAfterSale.CurrentStock.ShouldBe(8m); // 10 - 2 (yalnızca ara ürünün kendisi düştü)
        });
    }

    /// <summary>bkz. REST-209 - üretim emri (hem bileşen tüketimi hem çıktı girişi) şube "Sayımda" iken reddedilir.</summary>
    [Fact]
    public async Task CreateAsync_Should_Reject_When_Branch_Is_Frozen()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var tomato = await CreateDefinitionAsync();
            await CreateStockAsync(tomato.Id, initialStock: 100, unitCost: 10m);

            var sauceOutput = await CreateDefinitionAsync();
            await CreateStockAsync(sauceOutput.Id, initialStock: 0, unitCost: 0m);

            var recipe = await CreateProducibleRecipeAsync(tomato.Id, quantityPerPortion: 1m, sauceOutput.Id);

            var branchOperationStateManager = GetRequiredService<Restaurant.Shared.Organizations.BranchOperationStateManager>();
            await branchOperationStateManager.FreezeAsync(
                _branch.Id, Restaurant.Shared.Enums.BranchFreezeReason.StockCount, referenceId: null, Guid.NewGuid());

            var exception = await Assert.ThrowsAsync<BusinessException>(async () =>
            {
                await _productionOrderAppService.CreateAsync(new CreateProductionOrderDto
                {
                    RecipeId = recipe.Id,
                    TargetQuantity = 10m,
                    ActualQuantity = 10m
                });
            });

            exception.Code.ShouldBe("Shared:BranchOperation:StockFrozen");
        });
    }

    #region REST-211 - Stok Görünürlük Kısıtı

    [Fact]
    public async Task PreviewAsync_Should_Mask_CurrentStock_When_Branch_Is_Hidden()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var tomato = await CreateDefinitionAsync();
            await CreateStockAsync(tomato.Id, initialStock: 100, unitCost: 10m);

            var sauceOutput = await CreateDefinitionAsync();
            await CreateStockAsync(sauceOutput.Id, initialStock: 0, unitCost: 0m);

            var recipe = await CreateProducibleRecipeAsync(tomato.Id, quantityPerPortion: 1m, sauceOutput.Id);

            var stockVisibilityGuard = (FakeStockVisibilityGuard)GetRequiredService<IStockVisibilityGuard>();
            stockVisibilityGuard.SetHidden(_branch.Id, true);
            try
            {
                var requirements = await _productionOrderAppService.PreviewAsync(new PreviewProductionOrderDto
                {
                    RecipeId = recipe.Id,
                    TargetQuantity = 10m
                });

                var requirement = requirements.Single();
                requirement.CurrentStock.ShouldBeNull();
                requirement.IsStockSufficient.ShouldBeNull();
            }
            finally
            {
                stockVisibilityGuard.SetHidden(_branch.Id, false);
            }
        });
    }

    [Fact]
    public async Task PreviewAsync_Should_Not_Mask_CurrentStock_When_Branch_Is_Not_Hidden()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var tomato = await CreateDefinitionAsync();
            await CreateStockAsync(tomato.Id, initialStock: 100, unitCost: 10m);

            var sauceOutput = await CreateDefinitionAsync();
            await CreateStockAsync(sauceOutput.Id, initialStock: 0, unitCost: 0m);

            var recipe = await CreateProducibleRecipeAsync(tomato.Id, quantityPerPortion: 1m, sauceOutput.Id);

            var requirements = await _productionOrderAppService.PreviewAsync(new PreviewProductionOrderDto
            {
                RecipeId = recipe.Id,
                TargetQuantity = 10m
            });

            var requirement = requirements.Single();
            requirement.CurrentStock.ShouldNotBeNull();
            requirement.IsStockSufficient.ShouldNotBeNull();
        });
    }

    #endregion
}
