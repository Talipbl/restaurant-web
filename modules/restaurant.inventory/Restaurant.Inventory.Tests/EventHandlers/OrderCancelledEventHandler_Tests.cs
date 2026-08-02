using Restaurant.Inventory.EventHandlers;
using Restaurant.Inventory.Entities;
using Restaurant.Order.Etos;
using Restaurant.Recipes;
using Shouldly;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Volo.Abp.Domain.Repositories;
using Xunit;

namespace Restaurant.Inventory.Tests.EventHandlers;

/// <summary>
/// OrderCancelledEventHandler'ın idempotent olduğunu (bkz. OrderCompletedEventHandler_Tests - aynı
/// gerekçe) ve daha önce düşülen malzemeleri "Return" tipinde geri aldığını doğrular (REST-137).
/// </summary>
public class OrderCancelledEventHandler_Tests : InventoryIntegrationTestBase
{
    private readonly OrderCancelledEventHandler _handler;
    private readonly OrderCompletedEventHandler _completedHandler;
    private readonly IRepository<ProcessedOrderEvent, Guid> _processedOrderEventRepository;
    private readonly IRepository<Recipe, Guid> _recipeRepository;
    private readonly IRepository<IngredientDefinition, Guid> _definitionRepository;
    private readonly IRepository<Ingredient, Guid> _ingredientRepository;
    private readonly IRepository<StockTransaction, Guid> _stockTransactionRepository;

    public OrderCancelledEventHandler_Tests()
    {
        _handler = GetRequiredService<OrderCancelledEventHandler>();
        _completedHandler = GetRequiredService<OrderCompletedEventHandler>();
        _processedOrderEventRepository = GetRequiredService<IRepository<ProcessedOrderEvent, Guid>>();
        _recipeRepository = GetRequiredService<IRepository<Recipe, Guid>>();
        _definitionRepository = GetRequiredService<IRepository<IngredientDefinition, Guid>>();
        _ingredientRepository = GetRequiredService<IRepository<Ingredient, Guid>>();
        _stockTransactionRepository = GetRequiredService<IRepository<StockTransaction, Guid>>();
    }

    private static OrderCancelledEto CreateEventData(Guid orderId, Guid? organizationUnitId = null, string orderNumber = "00001-20260801-0002")
    {
        return new OrderCancelledEto
        {
            OrderId = orderId,
            OrganizationUnitId = organizationUnitId ?? Guid.NewGuid(),
            OrderNumber = orderNumber,
            CancelledAt = DateTime.Now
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
        ingredient.AdjustStock(initialStock, "Initial stock for test");
        return await _ingredientRepository.InsertAsync(ingredient, autoSave: true);
    }

    [Fact]
    public async Task HandleEventAsync_Should_Create_ProcessedOrderEvent_Record()
    {
        var orderId = Guid.NewGuid();

        await WithUnitOfWorkAsync(() => _handler.HandleEventAsync(CreateEventData(orderId)));

        await WithUnitOfWorkAsync(async () =>
        {
            var count = await _processedOrderEventRepository.CountAsync(x =>
                x.OrderId == orderId && x.EventType == ProcessedOrderEventType.Cancelled);

            count.ShouldBe(1);
        });
    }

    [Fact]
    public async Task HandleEventAsync_Should_Not_Create_Second_Record_When_Event_Processed_Twice()
    {
        var orderId = Guid.NewGuid();

        await WithUnitOfWorkAsync(() => _handler.HandleEventAsync(CreateEventData(orderId)));
        await WithUnitOfWorkAsync(() => _handler.HandleEventAsync(CreateEventData(orderId)));

        await WithUnitOfWorkAsync(async () =>
        {
            var count = await _processedOrderEventRepository.CountAsync(x =>
                x.OrderId == orderId && x.EventType == ProcessedOrderEventType.Cancelled);

            count.ShouldBe(1);
        });
    }

    /// <summary>
    /// Aynı sipariş için Completed ve Cancelled event türleri BAĞIMSIZ işlenmeli - unique index
    /// (OrderId, EventType) üzerinde olduğundan bu senaryo engellenmemeli.
    /// </summary>
    [Fact]
    public async Task Completed_And_Cancelled_Records_For_Same_Order_Should_Coexist()
    {
        var orderId = Guid.NewGuid();

        await WithUnitOfWorkAsync(() => _completedHandler.HandleEventAsync(new OrderCompletedEto
        {
            OrderId = orderId,
            OrganizationUnitId = Guid.NewGuid(),
            OrderNumber = "00001-20260801-0003",
            CompletedAt = DateTime.Now
        }));

        await WithUnitOfWorkAsync(() => _handler.HandleEventAsync(CreateEventData(orderId)));

        await WithUnitOfWorkAsync(async () =>
        {
            (await _processedOrderEventRepository.CountAsync(x => x.OrderId == orderId)).ShouldBe(2);
        });
    }

    /// <summary>Hiç düşüm yapılmamış siparişte (ör. Open aşamasında iptal) stok tarafında no-op olmalı.</summary>
    [Fact]
    public async Task HandleEventAsync_Should_Be_NoOp_When_Nothing_Was_Consumed()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var branchId = Guid.NewGuid();
            var definition = await CreateDefinitionAsync();
            var ingredient = await CreateStockAsync(definition.Id, branchId, initialStock: 50);

            await _handler.HandleEventAsync(CreateEventData(
                Guid.NewGuid(), branchId, orderNumber: "00001-20260801-9999"));

            var reloaded = await _ingredientRepository.GetAsync(ingredient.Id);
            reloaded.CurrentStock.ShouldBe(50m); // değişmedi
        });
    }

    [Fact]
    public async Task HandleEventAsync_Should_Return_Previously_Consumed_Stock()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var branchId = Guid.NewGuid();
            var productId = Guid.NewGuid();
            const string orderNumber = "00001-20260801-0100";

            var definition = await CreateDefinitionAsync();
            var ingredient = await CreateStockAsync(definition.Id, branchId, initialStock: 100);

            var recipe = new Recipe(Guid.NewGuid(), productId, portionSize: 1);
            recipe.AddItem(definition.Id, quantity: 4m, unitCode: "kg");
            await _recipeRepository.InsertAsync(recipe, autoSave: true);

            // Önce sipariş kapanıp stok düşülüyor (6kg x ... = 4*3=12kg tüketim).
            await _completedHandler.HandleEventAsync(new OrderCompletedEto
            {
                OrderId = Guid.NewGuid(),
                OrganizationUnitId = branchId,
                OrderNumber = orderNumber,
                CompletedAt = DateTime.Now,
                Lines = new List<OrderLineEto> { new() { ProductId = productId, Quantity = 3m } }
            });

            var afterConsumption = await _ingredientRepository.GetAsync(ingredient.Id);
            afterConsumption.CurrentStock.ShouldBe(88m); // 100 - 12

            // Şimdi aynı sipariş numarasıyla iptal event'i - tüketilen 12kg geri gelmeli.
            await _handler.HandleEventAsync(CreateEventData(Guid.NewGuid(), branchId, orderNumber));

            var afterCancel = await _ingredientRepository.GetAsync(ingredient.Id);
            afterCancel.CurrentStock.ShouldBe(100m);

            var returnTransactions = await _stockTransactionRepository.GetListAsync(x =>
                x.ReferenceNumber == orderNumber && x.Type == StockTransactionType.Return);

            returnTransactions.ShouldHaveSingleItem();
            returnTransactions.Single().Quantity.ShouldBe(12m);
        });
    }
}
