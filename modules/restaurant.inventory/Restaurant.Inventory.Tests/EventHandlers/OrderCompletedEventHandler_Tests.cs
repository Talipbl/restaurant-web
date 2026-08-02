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
/// OrderCompletedEventHandler'ın idempotent olduğunu (bkz. REST-103/132) ve reçete bazlı gerçek
/// stok düşümünü (REST-104/134/135/136) doğrular.
/// </summary>
public class OrderCompletedEventHandler_Tests : InventoryIntegrationTestBase
{
    private readonly OrderCompletedEventHandler _handler;
    private readonly IRepository<ProcessedOrderEvent, Guid> _processedOrderEventRepository;
    private readonly IRepository<Recipe, Guid> _recipeRepository;
    private readonly IRepository<IngredientDefinition, Guid> _definitionRepository;
    private readonly IRepository<Ingredient, Guid> _ingredientRepository;
    private readonly InventoryManager _inventoryManager;
    private readonly ISettingManager _settingManager;

    public OrderCompletedEventHandler_Tests()
    {
        _handler = GetRequiredService<OrderCompletedEventHandler>();
        _processedOrderEventRepository = GetRequiredService<IRepository<ProcessedOrderEvent, Guid>>();
        _recipeRepository = GetRequiredService<IRepository<Recipe, Guid>>();
        _definitionRepository = GetRequiredService<IRepository<IngredientDefinition, Guid>>();
        _ingredientRepository = GetRequiredService<IRepository<Ingredient, Guid>>();
        _inventoryManager = GetRequiredService<InventoryManager>();
        _settingManager = GetRequiredService<ISettingManager>();
    }

    private static OrderCompletedEto CreateEventData(
        Guid orderId, Guid organizationUnitId, List<OrderLineEto>? lines = null, string orderNumber = "00001-20260801-0001")
    {
        return new OrderCompletedEto
        {
            OrderId = orderId,
            OrganizationUnitId = organizationUnitId,
            OrderNumber = orderNumber,
            CompletedAt = DateTime.Now,
            Lines = lines ?? new List<OrderLineEto>()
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

    #region Idempotency (REST-132)

    [Fact]
    public async Task HandleEventAsync_Should_Create_ProcessedOrderEvent_Record()
    {
        var orderId = Guid.NewGuid();

        await WithUnitOfWorkAsync(() => _handler.HandleEventAsync(CreateEventData(orderId, Guid.NewGuid())));

        await WithUnitOfWorkAsync(async () =>
        {
            var count = await _processedOrderEventRepository.CountAsync(x =>
                x.OrderId == orderId && x.EventType == ProcessedOrderEventType.Completed);

            count.ShouldBe(1);
        });
    }

    [Fact]
    public async Task HandleEventAsync_Should_Not_Create_Second_Record_When_Event_Processed_Twice()
    {
        var orderId = Guid.NewGuid();
        var eventData = CreateEventData(orderId, Guid.NewGuid());

        await WithUnitOfWorkAsync(() => _handler.HandleEventAsync(eventData));
        await WithUnitOfWorkAsync(() => _handler.HandleEventAsync(eventData));

        await WithUnitOfWorkAsync(async () =>
        {
            var count = await _processedOrderEventRepository.CountAsync(x =>
                x.OrderId == orderId && x.EventType == ProcessedOrderEventType.Completed);

            count.ShouldBe(1);
        });
    }

    /// <summary>Farklı sipariş id'leri için ayrı kayıt oluşmalı - idempotency kontrolü OrderId'ye özgü.</summary>
    [Fact]
    public async Task HandleEventAsync_Should_Create_Separate_Records_For_Different_Orders()
    {
        var firstOrderId = Guid.NewGuid();
        var secondOrderId = Guid.NewGuid();

        await WithUnitOfWorkAsync(() => _handler.HandleEventAsync(CreateEventData(firstOrderId, Guid.NewGuid())));
        await WithUnitOfWorkAsync(() => _handler.HandleEventAsync(CreateEventData(secondOrderId, Guid.NewGuid())));

        await WithUnitOfWorkAsync(async () =>
        {
            (await _processedOrderEventRepository.CountAsync(x => x.OrderId == firstOrderId)).ShouldBe(1);
            (await _processedOrderEventRepository.CountAsync(x => x.OrderId == secondOrderId)).ShouldBe(1);
        });
    }

    #endregion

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

            var eventData = CreateEventData(Guid.NewGuid(), branchId, new List<OrderLineEto>
            {
                new() { ProductId = productId, Quantity = 3m } // 3 porsiyon x 2kg = 6kg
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
            var otherBranchId = Guid.NewGuid();
            var productId = Guid.NewGuid();
            var definition = await CreateDefinitionAsync();
            await CreateStockAsync(definition.Id, branchId, initialStock: 100);

            await CreateRecipeAsync(productId, definition.Id, quantityPerPortion: 2m); // tenant-geneli
            await CreateRecipeAsync(productId, definition.Id, quantityPerPortion: 5m, organizationUnitIds: new[] { branchId }); // şubeye özel

            var eventData = CreateEventData(Guid.NewGuid(), branchId, new List<OrderLineEto>
            {
                new() { ProductId = productId, Quantity = 1m }
            });

            await _handler.HandleEventAsync(eventData);

            var ingredient = (await _ingredientRepository.GetListAsync(
                x => x.IngredientDefinitionId == definition.Id && x.OrganizationUnitId == branchId)).Single();

            // Şubeye özel reçete (5kg) kullanılmalı, tenant geneli (2kg) DEĞİL.
            ingredient.CurrentStock.ShouldBe(95m);
        });
    }

    [Fact]
    public async Task HandleEventAsync_Should_Aggregate_Same_Ingredient_Across_Multiple_Lines()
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

            var eventData = CreateEventData(Guid.NewGuid(), branchId, new List<OrderLineEto>
            {
                new() { ProductId = firstProductId, Quantity = 2m },  // 2kg
                new() { ProductId = secondProductId, Quantity = 3m }  // 6kg
            });

            await _handler.HandleEventAsync(eventData);

            var ingredient = (await _ingredientRepository.GetListAsync(
                x => x.IngredientDefinitionId == definition.Id && x.OrganizationUnitId == branchId)).Single();

            ingredient.CurrentStock.ShouldBe(92m); // 100 - (2 + 6)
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
            var eventData = CreateEventData(orderId, branchId, new List<OrderLineEto>
            {
                new() { ProductId = Guid.NewGuid(), Quantity = 1m } // hiç reçetesi yok
            });

            await Should.NotThrowAsync(() => _handler.HandleEventAsync(eventData));

            var processed = await _processedOrderEventRepository.AnyAsync(x => x.OrderId == orderId);
            processed.ShouldBeTrue();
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
                var eventData = CreateEventData(orderId, branchId, new List<OrderLineEto>
                {
                    new() { ProductId = Guid.NewGuid(), Quantity = 1m }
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

    #region Yetersiz stok (REST-136 - mevcut AllowNegativeStock ayarı üzerinden)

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

            var eventData = CreateEventData(Guid.NewGuid(), branchId, new List<OrderLineEto>
            {
                new() { ProductId = productId, Quantity = 1m }
            });

            var exception = await Record.ExceptionAsync(() => _handler.HandleEventAsync(eventData));

            exception.ShouldNotBeNull();
            exception.ShouldBeOfType<BusinessException>();
        });
    }

    /// <summary>
    /// Handler yetersiz stokta exception fırlatıp UOW'u tamamlamadan çıktığından, ProcessedOrderEvent
    /// kaydı OLUŞMAMALI - aksi halde gerçek stok düşümü hiç yapılmadan "işlendi" işaretlenmiş olurdu.
    /// </summary>
    [Fact]
    public async Task HandleEventAsync_Should_Not_Create_ProcessedOrderEvent_When_Consumption_Fails()
    {
        var orderId = Guid.NewGuid();

        await WithUnitOfWorkAsync(async () =>
        {
            var branchId = Guid.NewGuid();
            var productId = Guid.NewGuid();
            var definition = await CreateDefinitionAsync();
            await CreateStockAsync(definition.Id, branchId, initialStock: 1);
            await CreateRecipeAsync(productId, definition.Id, quantityPerPortion: 5m);

            var eventData = CreateEventData(orderId, branchId, new List<OrderLineEto>
            {
                new() { ProductId = productId, Quantity = 1m }
            });

            await Should.ThrowAsync<BusinessException>(() => _handler.HandleEventAsync(eventData));
        });

        await WithUnitOfWorkAsync(async () =>
        {
            var processed = await _processedOrderEventRepository.AnyAsync(x => x.OrderId == orderId);
            processed.ShouldBeFalse();
        });
    }

    #endregion
}
