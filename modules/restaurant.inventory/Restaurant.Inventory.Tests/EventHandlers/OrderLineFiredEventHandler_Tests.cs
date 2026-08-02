using Restaurant.Inventory.EventHandlers;
using Restaurant.Inventory.Entities;
using Restaurant.Inventory.Services;
using Restaurant.Inventory.Settings;
using Restaurant.Order.Etos;
using Restaurant.Recipes;
using Shouldly;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Volo.Abp;
using Volo.Abp.Domain.Repositories;
using Volo.Abp.SettingManagement;
using Xunit;

namespace Restaurant.Inventory.Tests.EventHandlers;

/// <summary>
/// OrderLineFiredEventHandler'ın reçete bazlı stok düşümünü (REST-104/134/135/136) ve satır
/// bazlı iz sürülebilirliğini (StockTransaction.OrderLineId - REST-135/195) doğrular. Ayrı bir
/// idempotency tablosu artık yok (bkz. sınıf üstü açıklama, OrderLineFiredEventHandler) - senkron
/// (onUnitOfWorkComplete:false) çağrı deseninde yeniden teslimat söz konusu değil.
/// </summary>
public class OrderLineFiredEventHandler_Tests : InventoryIntegrationTestBase
{
    private readonly OrderLineFiredEventHandler _handler;
    private readonly IRepository<Recipe, Guid> _recipeRepository;
    private readonly IRepository<IngredientDefinition, Guid> _definitionRepository;
    private readonly IRepository<Ingredient, Guid> _ingredientRepository;
    private readonly IRepository<StockTransaction, Guid> _stockTransactionRepository;
    private readonly ISettingManager _settingManager;

    public OrderLineFiredEventHandler_Tests()
    {
        _handler = GetRequiredService<OrderLineFiredEventHandler>();
        _recipeRepository = GetRequiredService<IRepository<Recipe, Guid>>();
        _definitionRepository = GetRequiredService<IRepository<IngredientDefinition, Guid>>();
        _ingredientRepository = GetRequiredService<IRepository<Ingredient, Guid>>();
        _stockTransactionRepository = GetRequiredService<IRepository<StockTransaction, Guid>>();
        _settingManager = GetRequiredService<ISettingManager>();
    }

    private static OrderLineFiredEto CreateEventData(
        Guid orderId, Guid organizationUnitId, List<FiredOrderLineEto>? lines = null, string orderNumber = "00001-20260801-0001")
    {
        return new OrderLineFiredEto
        {
            OrderId = orderId,
            OrganizationUnitId = organizationUnitId,
            OrderNumber = orderNumber,
            FiredAt = DateTime.Now,
            Lines = lines ?? new List<FiredOrderLineEto>()
        };
    }

    private async Task<IngredientDefinition> CreateDefinitionAsync()
    {
        var baseUnit = new UnitOfMeasure("kg", "Kilogram", UnitType.Weight);
        var definition = new IngredientDefinition(
            Guid.NewGuid(),
            $"Ingredient-{Guid.NewGuid():N}",
            $"ING-{Guid.NewGuid():N}".Substring(0, 15),
            baseUnit);
        return await _definitionRepository.InsertAsync(definition, autoSave: true);
    }

    private async Task<Ingredient> CreateStockAsync(Guid definitionId, Guid organizationUnitId, decimal initialStock)
    {
        var ingredient = new Ingredient(Guid.NewGuid(), definitionId, unitCost: 10m)
        {
            OrganizationUnitId = organizationUnitId
        };

        if (initialStock > 0)
        {
            ingredient.AdjustStock(initialStock, "Initial stock for test");
        }

        return await _ingredientRepository.InsertAsync(ingredient, autoSave: true);
    }

    private async Task<Recipe> CreateRecipeAsync(
        Guid productId, Guid definitionId, decimal quantityPerPortion, IEnumerable<Guid>? organizationUnitIds = null)
    {
        var recipe = new Recipe(Guid.NewGuid(), productId, portionSize: 1, organizationUnitIds: organizationUnitIds);
        recipe.AddItem(definitionId, quantityPerPortion, "kg");
        return await _recipeRepository.InsertAsync(recipe, autoSave: true);
    }

    #region Reçete bazlı stok düşümü (REST-104/134/135)

    [Fact]
    public async Task HandleEventAsync_Should_Consume_Stock_According_To_TenantWide_Recipe()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var branchId = Guid.NewGuid();
            var productId = Guid.NewGuid();
            var definition = await CreateDefinitionAsync();
            await CreateStockAsync(definition.Id, branchId, initialStock: 100);
            await CreateRecipeAsync(productId, definition.Id, quantityPerPortion: 2m); // tenant-geneli

            var eventData = CreateEventData(Guid.NewGuid(), branchId, new List<FiredOrderLineEto>
            {
                new() { OrderLineId = 1, ProductId = productId, Quantity = 3m } // 3 porsiyon x 2kg = 6kg
            });

            await _handler.HandleEventAsync(eventData);

            var ingredient = (await _ingredientRepository.GetListAsync(
                x => x.IngredientDefinitionId == definition.Id && x.OrganizationUnitId == branchId)).Single();

            ingredient.CurrentStock.ShouldBe(94m); // 100 - 6
        });
    }

    [Fact]
    public async Task HandleEventAsync_Should_Prefer_BranchSpecific_Recipe_Over_TenantWide()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var branchId = Guid.NewGuid();
            var productId = Guid.NewGuid();
            var definition = await CreateDefinitionAsync();
            await CreateStockAsync(definition.Id, branchId, initialStock: 100);

            await CreateRecipeAsync(productId, definition.Id, quantityPerPortion: 2m); // tenant-geneli
            await CreateRecipeAsync(productId, definition.Id, quantityPerPortion: 5m, organizationUnitIds: new[] { branchId }); // şubeye özel

            var eventData = CreateEventData(Guid.NewGuid(), branchId, new List<FiredOrderLineEto>
            {
                new() { OrderLineId = 1, ProductId = productId, Quantity = 1m }
            });

            await _handler.HandleEventAsync(eventData);

            var ingredient = (await _ingredientRepository.GetListAsync(
                x => x.IngredientDefinitionId == definition.Id && x.OrganizationUnitId == branchId)).Single();

            // Şubeye özel reçete (5kg) kullanılmalı, tenant geneli (2kg) DEĞİL.
            ingredient.CurrentStock.ShouldBe(95m);
        });
    }

    [Fact]
    public async Task HandleEventAsync_Should_Aggregate_Same_Ingredient_Across_Multiple_Lines_For_Precheck()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var branchId = Guid.NewGuid();
            var firstProductId = Guid.NewGuid();
            var secondProductId = Guid.NewGuid();
            var definition = await CreateDefinitionAsync();
            await CreateStockAsync(definition.Id, branchId, initialStock: 100);

            await CreateRecipeAsync(firstProductId, definition.Id, quantityPerPortion: 1m);
            await CreateRecipeAsync(secondProductId, definition.Id, quantityPerPortion: 2m);

            var eventData = CreateEventData(Guid.NewGuid(), branchId, new List<FiredOrderLineEto>
            {
                new() { OrderLineId = 1, ProductId = firstProductId, Quantity = 2m },  // 2kg
                new() { OrderLineId = 2, ProductId = secondProductId, Quantity = 3m }  // 6kg
            });

            await _handler.HandleEventAsync(eventData);

            var ingredient = (await _ingredientRepository.GetListAsync(
                x => x.IngredientDefinitionId == definition.Id && x.OrganizationUnitId == branchId)).Single();

            ingredient.CurrentStock.ShouldBe(92m); // 100 - (2 + 6)
        });
    }

    /// <summary>
    /// Ön kontrol TÜM satırların toplam ihtiyacına göre TEK seferde yapılsa da, gerçek düşüm
    /// SATIR BAZINDA ayrı StockTransaction kayıtları üretmeli - her biri kendi OrderLineId'sini
    /// taşımalı (bkz. REST-135/195). Aynı malzemeyi kullanan iki satır, TEK birleşik kayıt yerine
    /// İKİ ayrı kayıt bırakmalı.
    /// </summary>
    [Fact]
    public async Task HandleEventAsync_Should_Create_Separate_StockTransaction_Per_Line_With_OrderLineId()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var branchId = Guid.NewGuid();
            var firstProductId = Guid.NewGuid();
            var secondProductId = Guid.NewGuid();
            var definition = await CreateDefinitionAsync();
            await CreateStockAsync(definition.Id, branchId, initialStock: 100);

            await CreateRecipeAsync(firstProductId, definition.Id, quantityPerPortion: 1m);
            await CreateRecipeAsync(secondProductId, definition.Id, quantityPerPortion: 2m);

            var eventData = CreateEventData(Guid.NewGuid(), branchId, new List<FiredOrderLineEto>
            {
                new() { OrderLineId = 11, ProductId = firstProductId, Quantity = 2m },  // 2kg
                new() { OrderLineId = 22, ProductId = secondProductId, Quantity = 3m }  // 6kg
            });

            await _handler.HandleEventAsync(eventData);

            var transactions = await _stockTransactionRepository.GetListAsync(
                x => x.Type == StockTransactionType.Sale);

            transactions.Count.ShouldBe(2);
            transactions.ShouldContain(t => t.OrderLineId == 11 && t.Quantity == -2m);
            transactions.ShouldContain(t => t.OrderLineId == 22 && t.Quantity == -6m);
        });
    }

    #endregion

    #region Reçetesiz ürün politikası (REST-136)

    [Fact]
    public async Task HandleEventAsync_Should_Skip_Line_Without_Throwing_When_No_Recipe_And_Policy_Is_Warn()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var branchId = Guid.NewGuid();
            var orderId = Guid.NewGuid();
            var eventData = CreateEventData(orderId, branchId, new List<FiredOrderLineEto>
            {
                new() { OrderLineId = 1, ProductId = Guid.NewGuid(), Quantity = 1m } // hiç reçetesi yok
            });

            await Should.NotThrowAsync(() => _handler.HandleEventAsync(eventData));
        });
    }

    [Fact]
    public async Task HandleEventAsync_Should_Throw_When_No_Recipe_And_RejectPolicy_Enabled()
    {
        await WithUnitOfWorkAsync(async () =>
            await _settingManager.SetForCurrentTenantAsync(InventorySettings.RejectSaleWithoutRecipe, "true"));

        try
        {
            await WithUnitOfWorkAsync(async () =>
            {
                var branchId = Guid.NewGuid();
                var orderId = Guid.NewGuid();
                var eventData = CreateEventData(orderId, branchId, new List<FiredOrderLineEto>
                {
                    new() { OrderLineId = 1, ProductId = Guid.NewGuid(), Quantity = 1m }
                });

                var exception = await Record.ExceptionAsync(() => _handler.HandleEventAsync(eventData));

                exception.ShouldNotBeNull();
                exception.ShouldBeOfType<BusinessException>();
                ((BusinessException)exception).Code.ShouldBe(InventoryErrorCodes.ProductHasNoActiveRecipeForSale);
            });
        }
        finally
        {
            await WithUnitOfWorkAsync(async () =>
                await _settingManager.SetForCurrentTenantAsync(InventorySettings.RejectSaleWithoutRecipe, "false"));
        }
    }

    #endregion

    #region Yetersiz stok (batch ön kontrol)

    [Fact]
    public async Task HandleEventAsync_Should_Throw_When_Stock_Insufficient_And_NegativeStock_Not_Allowed()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var branchId = Guid.NewGuid();
            var productId = Guid.NewGuid();
            var definition = await CreateDefinitionAsync();
            await CreateStockAsync(definition.Id, branchId, initialStock: 1); // çok az stok
            await CreateRecipeAsync(productId, definition.Id, quantityPerPortion: 5m);

            var eventData = CreateEventData(Guid.NewGuid(), branchId, new List<FiredOrderLineEto>
            {
                new() { OrderLineId = 1, ProductId = productId, Quantity = 1m }
            });

            var exception = await Record.ExceptionAsync(() => _handler.HandleEventAsync(eventData));

            exception.ShouldNotBeNull();
            exception.ShouldBeOfType<BusinessException>();
        });
    }

    /// <summary>
    /// Ön kontrol yetersiz stok bulduğunda HİÇBİR satır için düşüm yapılmamalı (hepsi ya da
    /// hiçbiri) - aksi halde bazı satırlar düşülmüş, bazıları düşülmemiş yarım bir durumda kalırdı.
    /// </summary>
    [Fact]
    public async Task HandleEventAsync_Should_Not_Consume_Any_Line_When_Precheck_Fails()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var branchId = Guid.NewGuid();
            var sufficientProductId = Guid.NewGuid();
            var insufficientProductId = Guid.NewGuid();
            var sufficientDefinition = await CreateDefinitionAsync();
            var insufficientDefinition = await CreateDefinitionAsync();
            await CreateStockAsync(sufficientDefinition.Id, branchId, initialStock: 100);
            await CreateStockAsync(insufficientDefinition.Id, branchId, initialStock: 1);
            await CreateRecipeAsync(sufficientProductId, sufficientDefinition.Id, quantityPerPortion: 1m);
            await CreateRecipeAsync(insufficientProductId, insufficientDefinition.Id, quantityPerPortion: 5m);

            var eventData = CreateEventData(Guid.NewGuid(), branchId, new List<FiredOrderLineEto>
            {
                new() { OrderLineId = 1, ProductId = sufficientProductId, Quantity = 1m },
                new() { OrderLineId = 2, ProductId = insufficientProductId, Quantity = 1m }
            });

            await Should.ThrowAsync<BusinessException>(() => _handler.HandleEventAsync(eventData));

            var sufficientIngredient = (await _ingredientRepository.GetListAsync(
                x => x.IngredientDefinitionId == sufficientDefinition.Id && x.OrganizationUnitId == branchId)).Single();

            sufficientIngredient.CurrentStock.ShouldBe(100m); // hiç dokunulmamalı
        });
    }

    #endregion
}
