using Restaurant.Inventory.EventHandlers;
using Restaurant.Inventory.Entities;
using Restaurant.Order.Etos;
using Restaurant.Products.Entities;
using Restaurant.Products.Enums;
using Shouldly;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Volo.Abp;
using Volo.Abp.Domain.Repositories;
using Xunit;

namespace Restaurant.Inventory.Tests.EventHandlers;

/// <summary>
/// "kolayı mutfağa gönderemem" - mutfak gerektirmeyen (StockMode≠Recipe)
/// ürünler mutfak atlanarak doğrudan Teslim'e geçtiğinde de stoktan düşmeli. Bu handler,
/// OrderLineFiredEventHandler ile AYNI OrderLineStockConsumptionService'i paylaştığından (bkz. o
/// servisin ve OrderLineFiredEventHandler_Tests'in kapsamlı testleri), burada yalnızca "olay
/// hiç mutfağa uğramadan da tüketimi doğru tetikliyor mu" doğrulanır - reçete/alt reçete/batch
/// ön kontrol gibi ortak mantığın tüm varyasyonları tekrar edilmez.
/// </summary>
public class OrderLineDeliveredEventHandler_Tests : InventoryIntegrationTestBase
{
    private readonly OrderLineDeliveredEventHandler _handler;
    private readonly OrderLineAddedEventHandler _addedHandler;
    private readonly IRepository<IngredientDefinition, Guid> _definitionRepository;
    private readonly IRepository<Ingredient, Guid> _ingredientRepository;
    private readonly IRepository<StockTransaction, Guid> _stockTransactionRepository;
    private readonly IRepository<Product, Guid> _productRepository;
    private readonly IRepository<ProductVariant, Guid> _productVariantRepository;

    public OrderLineDeliveredEventHandler_Tests()
    {
        _handler = GetRequiredService<OrderLineDeliveredEventHandler>();
        _addedHandler = GetRequiredService<OrderLineAddedEventHandler>();
        _definitionRepository = GetRequiredService<IRepository<IngredientDefinition, Guid>>();
        _ingredientRepository = GetRequiredService<IRepository<Ingredient, Guid>>();
        _stockTransactionRepository = GetRequiredService<IRepository<StockTransaction, Guid>>();
        _productRepository = GetRequiredService<IRepository<Product, Guid>>();
        _productVariantRepository = GetRequiredService<IRepository<ProductVariant, Guid>>();
    }

    private static OrderLineDeliveredEto CreateEventData(
        Guid orderId, Guid organizationUnitId, List<DeliveredOrderLineEto>? lines = null, string orderNumber = "00001-20260801-0001")
    {
        return new OrderLineDeliveredEto
        {
            OrderId = orderId,
            OrganizationUnitId = organizationUnitId,
            OrderNumber = orderNumber,
            DeliveredAt = DateTime.Now,
            Lines = lines ?? new List<DeliveredOrderLineEto>()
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

    private async Task<Guid> CreateDirectStockLinkProductAsync(Guid ingredientDefinitionId, decimal quantity, string unitCode)
    {
        var product = new Product(
            Guid.NewGuid(),
            $"Product-{Guid.NewGuid():N}",
            $"PRD-{Guid.NewGuid():N}".Substring(0, 15),
            Guid.NewGuid());
        await _productRepository.InsertAsync(product, autoSave: true);

        var variant = new ProductVariant(
            Guid.NewGuid(), product.Id, name: null,
            $"VAR-{Guid.NewGuid():N}".Substring(0, 15),
            price: 10m, unit: "pcs", currency: "TRY", isDefault: true);
        variant.SetStockMode(ProductStockMode.DirectStockLink, ingredientDefinitionId, quantity, unitCode);
        await _productVariantRepository.InsertAsync(variant, autoSave: true);
        return variant.Id;
    }

    private async Task<Guid> CreateNoneModeProductAsync()
    {
        var product = new Product(
            Guid.NewGuid(),
            $"Product-{Guid.NewGuid():N}",
            $"PRD-{Guid.NewGuid():N}".Substring(0, 15),
            Guid.NewGuid());
        await _productRepository.InsertAsync(product, autoSave: true);

        var variant = new ProductVariant(
            Guid.NewGuid(), product.Id, name: null,
            $"VAR-{Guid.NewGuid():N}".Substring(0, 15),
            price: 10m, unit: "pcs", currency: "TRY", isDefault: true);
        variant.SetStockMode(ProductStockMode.None, null, null, null);
        await _productVariantRepository.InsertAsync(variant, autoSave: true);
        return variant.Id;
    }

    /// <summary>Ana senaryo: "kolayı mutfağa gönderemem" - satır hiç InKitchen'a uğramadan (Fire hiç tetiklenmeden) doğrudan Teslim ile stoktan düşer.</summary>
    [Fact]
    public async Task HandleEventAsync_Should_Consume_DirectStockLink_Product_Without_Ever_Being_Fired()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var branchId = Guid.NewGuid();
            var colaDefinition = await CreateDefinitionAsync();
            await CreateStockAsync(colaDefinition.Id, branchId, initialStock: 100);

            var colaProductId = await CreateDirectStockLinkProductAsync(colaDefinition.Id, quantity: 1m, unitCode: "kg");

            var eventData = CreateEventData(Guid.NewGuid(), branchId, new List<DeliveredOrderLineEto>
            {
                new() { OrderLineId = 1, ProductVariantId = colaProductId, Quantity = 5m } // 5 kola * 1kg = 5kg
            });

            await _addedHandler.FreezePlansAsync(eventData);
            await _handler.HandleEventAsync(eventData);

            var ingredient = (await _ingredientRepository.GetListAsync(
                x => x.IngredientDefinitionId == colaDefinition.Id && x.OrganizationUnitId == branchId)).Single();

            ingredient.CurrentStock.ShouldBe(95m); // 100 - 5
        });
    }

    [Fact]
    public async Task HandleEventAsync_Should_Create_StockTransaction_With_Sale_Type_And_OrderLineId()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var branchId = Guid.NewGuid();
            var colaDefinition = await CreateDefinitionAsync();
            await CreateStockAsync(colaDefinition.Id, branchId, initialStock: 100);
            var colaProductId = await CreateDirectStockLinkProductAsync(colaDefinition.Id, quantity: 1m, unitCode: "kg");

            var eventData = CreateEventData(Guid.NewGuid(), branchId, new List<DeliveredOrderLineEto>
            {
                new() { OrderLineId = 7, ProductVariantId = colaProductId, Quantity = 2m }
            });

            await _addedHandler.FreezePlansAsync(eventData);
            await _handler.HandleEventAsync(eventData);

            var transaction = (await _stockTransactionRepository.GetListAsync(
                x => x.Type == StockTransactionType.Sale)).Single();

            transaction.OrderLineId.ShouldBe(7);
            transaction.Quantity.ShouldBe(-2m);
        });
    }

    [Fact]
    public async Task HandleEventAsync_Should_Not_Create_Any_StockTransaction_For_None_Mode_Product()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var branchId = Guid.NewGuid();
            var kuverProductId = await CreateNoneModeProductAsync();

            var eventData = CreateEventData(Guid.NewGuid(), branchId, new List<DeliveredOrderLineEto>
            {
                new() { OrderLineId = 1, ProductVariantId = kuverProductId, Quantity = 1m }
            });

            await _addedHandler.FreezePlansAsync(eventData);
            await Should.NotThrowAsync(() => _handler.HandleEventAsync(eventData));

            var transactions = await _stockTransactionRepository.GetListAsync(x => x.Type == StockTransactionType.Sale);
            transactions.ShouldBeEmpty();
        });
    }

    [Fact]
    public async Task HandleEventAsync_Should_Throw_When_Stock_Insufficient_And_NegativeStock_Not_Allowed()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var branchId = Guid.NewGuid();
            var colaDefinition = await CreateDefinitionAsync();
            await CreateStockAsync(colaDefinition.Id, branchId, initialStock: 1); // çok az stok
            var colaProductId = await CreateDirectStockLinkProductAsync(colaDefinition.Id, quantity: 5m, unitCode: "kg");

            var eventData = CreateEventData(Guid.NewGuid(), branchId, new List<DeliveredOrderLineEto>
            {
                new() { OrderLineId = 1, ProductVariantId = colaProductId, Quantity = 1m }
            });

            await _addedHandler.FreezePlansAsync(eventData);
            var exception = await Record.ExceptionAsync(() => _handler.HandleEventAsync(eventData));

            exception.ShouldNotBeNull();
            exception.ShouldBeOfType<BusinessException>();
        });
    }
}
