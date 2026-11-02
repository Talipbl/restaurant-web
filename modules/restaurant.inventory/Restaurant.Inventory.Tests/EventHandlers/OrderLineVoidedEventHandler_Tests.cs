using Restaurant.Inventory.EventHandlers;
using Restaurant.Inventory.Entities;
using Restaurant.Inventory.Features;
using Restaurant.Inventory.Tests.Fakes;
using Restaurant.Order;
using Restaurant.Order.Etos;
using Restaurant.Products.Entities;
using Restaurant.Recipes;
using Shouldly;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Volo.Abp.Domain.Repositories;
using Volo.Abp.Features;
using Xunit;

namespace Restaurant.Inventory.Tests.EventHandlers;

/// <summary>
/// OrderLineVoidedEventHandler'ın İkram'da (Comp) no-op kaldığını, Zayi'de (Waste) ise daha önce
/// (mutfağa gönderilirken) düşülen Sale hareketini TERS KAYIT ÇİFTİ ile telafi ettiğini doğrular
/// Orijinal Sale kaydı hiçbir zaman mutasyona uğramaz - yalnızca YENİ
/// kayıtlar eklenir.
/// </summary>
public class OrderLineVoidedEventHandler_Tests : InventoryIntegrationTestBase
{
    private readonly OrderLineAddedEventHandler _addedHandler;
    private readonly OrderLineFiredEventHandler _firedHandler;
    private readonly OrderLineVoidedEventHandler _voidedHandler;
    private readonly IRepository<Recipe, Guid> _recipeRepository;
    private readonly IRepository<IngredientDefinition, Guid> _definitionRepository;
    private readonly IRepository<Ingredient, Guid> _ingredientRepository;
    private readonly IRepository<StockTransaction, Guid> _stockTransactionRepository;
    private readonly IRepository<Product, Guid> _productRepository;
    private readonly IRepository<ProductVariant, Guid> _productVariantRepository;
    private readonly FakeFeatureChecker _featureChecker;

    public OrderLineVoidedEventHandler_Tests()
    {
        _addedHandler = GetRequiredService<OrderLineAddedEventHandler>();
        _firedHandler = GetRequiredService<OrderLineFiredEventHandler>();
        _voidedHandler = GetRequiredService<OrderLineVoidedEventHandler>();
        _recipeRepository = GetRequiredService<IRepository<Recipe, Guid>>();
        _definitionRepository = GetRequiredService<IRepository<IngredientDefinition, Guid>>();
        _ingredientRepository = GetRequiredService<IRepository<Ingredient, Guid>>();
        _stockTransactionRepository = GetRequiredService<IRepository<StockTransaction, Guid>>();
        _productRepository = GetRequiredService<IRepository<Product, Guid>>();
        _productVariantRepository = GetRequiredService<IRepository<ProductVariant, Guid>>();
        _featureChecker = (FakeFeatureChecker)GetRequiredService<IFeatureChecker>();
    }

    /// <summary>ProductConsumptionResolver gerçek bir ProductVariant satırı üzerinden StockMode okuyor.</summary>
    private async Task<Guid> CreateProductAsync()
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
        await _productVariantRepository.InsertAsync(variant, autoSave: true);
        return variant.Id;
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

    /// <summary>Bir satırı "mutfağa gönderilmiş" hale getirip (Sale hareketi oluşturup) OrderLineId'sini döner.</summary>
    private async Task<int> FireLineAsync(
        Guid orderId, Guid branchId, Guid productId, decimal quantity, string orderNumber, int orderLineId = 1)
    {
        var fired = new OrderLineFiredEto
        {
            OrderId = orderId,
            OrganizationUnitId = branchId,
            OrderNumber = orderNumber,
            FiredAt = DateTime.Now,
            Lines = new List<FiredOrderLineEto>
            {
                new() { OrderLineId = orderLineId, ProductVariantId = productId, Quantity = quantity }
            }
        };
        await _addedHandler.FreezePlansAsync(fired);
        await _firedHandler.HandleEventAsync(fired);

        return orderLineId;
    }

    [Fact]
    public async Task HandleEventAsync_Should_Be_NoOp_For_Comp()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var branchId = Guid.NewGuid();
            var productId = await CreateProductAsync();
            var definition = await CreateDefinitionAsync();
            var ingredient = await CreateStockAsync(definition.Id, branchId, initialStock: 100);
            var recipe = new Recipe(Guid.NewGuid(), productId, portionSize: 1);
            recipe.AddItem(definition.Id, quantity: 4m, unitCode: "kg");
            await _recipeRepository.InsertAsync(recipe, autoSave: true);

            const string orderNumber = "00001-20260801-0200";
            var orderLineId = await FireLineAsync(Guid.NewGuid(), branchId, productId, quantity: 2m, orderNumber);

            var afterFire = await _ingredientRepository.GetAsync(ingredient.Id);
            afterFire.CurrentStock.ShouldBe(92m); // 100 - 8

            await _voidedHandler.HandleEventAsync(new OrderLineVoidedEto
            {
                OrderId = Guid.NewGuid(),
                OrganizationUnitId = branchId,
                OrderNumber = orderNumber,
                OrderLineId = orderLineId,
                Type = OrderLineStatus.Comp,
                WasteReason = null
            });

            var afterComp = await _ingredientRepository.GetAsync(ingredient.Id);
            afterComp.CurrentStock.ShouldBe(92m); // değişmedi - ikram edilen ürün fiilen tüketildi
        });
    }

    [Fact]
    public async Task HandleEventAsync_Should_Reclassify_Sale_To_Waste_With_Reverse_Pair()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var branchId = Guid.NewGuid();
            var productId = await CreateProductAsync();
            var definition = await CreateDefinitionAsync();
            var ingredient = await CreateStockAsync(definition.Id, branchId, initialStock: 100);
            var recipe = new Recipe(Guid.NewGuid(), productId, portionSize: 1);
            recipe.AddItem(definition.Id, quantity: 4m, unitCode: "kg");
            await _recipeRepository.InsertAsync(recipe, autoSave: true);

            const string orderNumber = "00001-20260801-0201";
            var orderLineId = await FireLineAsync(Guid.NewGuid(), branchId, productId, quantity: 2m, orderNumber);

            var afterFire = await _ingredientRepository.GetAsync(ingredient.Id);
            afterFire.CurrentStock.ShouldBe(92m); // 100 - 8

            await _voidedHandler.HandleEventAsync(new OrderLineVoidedEto
            {
                OrderId = Guid.NewGuid(),
                OrganizationUnitId = branchId,
                OrderNumber = orderNumber,
                OrderLineId = orderLineId,
                Type = OrderLineStatus.Waste,
                WasteReason = WasteReason.CookingError
            });

            // Zayi stoğu GERİ GETİRMEZ - net stok Fire sonrasıyla aynı kalmalı, yalnızca sınıflandırma değişir.
            var afterWaste = await _ingredientRepository.GetAsync(ingredient.Id);
            afterWaste.CurrentStock.ShouldBe(92m);

            var transactions = (await _stockTransactionRepository.GetListAsync(
                x => x.OrderLineId == orderLineId)).OrderBy(x => x.CreationTime).ToList();

            transactions.Count.ShouldBe(3); // orijinal Sale + Sale ters kaydı + Waste

            var originalSale = transactions.Single(t => t.Type == StockTransactionType.Sale && t.Quantity < 0);
            originalSale.Quantity.ShouldBe(-8m); // orijinal kayıt DEĞİŞMEDİ

            var reversal = transactions.Single(t => t.Type == StockTransactionType.Sale && t.Quantity > 0);
            reversal.Quantity.ShouldBe(8m);

            var waste = transactions.Single(t => t.Type == StockTransactionType.Waste);
            waste.Quantity.ShouldBe(-8m);
        });
    }

    /// <summary>Satırın yerel kimliği kutu ile bulutta farklıdır; satıştan doğan her hareket satır anahtarını taşır.</summary>
    [Fact]
    public async Task Should_Carry_Order_Line_Key_On_Sale_Reversal_And_Waste_Transactions()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var branchId = Guid.NewGuid();
            var lineKey = Guid.NewGuid();
            var productId = await CreateProductAsync();
            var definition = await CreateDefinitionAsync();
            await CreateStockAsync(definition.Id, branchId, initialStock: 100);
            var recipe = new Recipe(Guid.NewGuid(), productId, portionSize: 1);
            recipe.AddItem(definition.Id, quantity: 4m, unitCode: "kg");
            await _recipeRepository.InsertAsync(recipe, autoSave: true);

            const string orderNumber = "00001-20261010-0353";
            var fired = new OrderLineFiredEto
            {
                OrderId = Guid.NewGuid(),
                OrganizationUnitId = branchId,
                OrderNumber = orderNumber,
                FiredAt = DateTime.Now,
                Lines = new List<FiredOrderLineEto>
                {
                    new() { OrderLineId = 7, OrderLineKey = lineKey, ProductVariantId = productId, Quantity = 1m }
                }
            };
            await _addedHandler.FreezePlansAsync(fired);
            await _firedHandler.HandleEventAsync(fired);
            await _voidedHandler.HandleEventAsync(new OrderLineVoidedEto
            {
                OrderId = Guid.NewGuid(),
                OrganizationUnitId = branchId,
                OrderNumber = orderNumber,
                OrderLineId = 7,
                OrderLineKey = lineKey,
                Type = OrderLineStatus.Waste,
                WasteReason = WasteReason.CookingError
            });

            var transactions = await _stockTransactionRepository.GetListAsync(x => x.OrderLineId == 7 && x.OrganizationUnitId == branchId);
            transactions.Count.ShouldBe(3);
            transactions.ShouldAllBe(x => x.OrderLineKey == lineKey);
        });
    }

    /// <summary>Inventory feature kapalıyken Zayi telafisi de ÇALIŞMAMALI
    /// (OrderLineFiredEventHandler_Tests.HandleEventAsync_Should_Not_Consume_Stock_When_Inventory_Feature_Disabled
    /// ile AYNI guard, ConsumeAsync değil doğrudan handler içinde kontrol edilir).</summary>
    [Fact]
    public async Task HandleEventAsync_Should_Be_NoOp_When_Inventory_Feature_Disabled()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var branchId = Guid.NewGuid();
            var productId = await CreateProductAsync();
            var definition = await CreateDefinitionAsync();
            var ingredient = await CreateStockAsync(definition.Id, branchId, initialStock: 100);
            var recipe = new Recipe(Guid.NewGuid(), productId, portionSize: 1);
            recipe.AddItem(definition.Id, quantity: 4m, unitCode: "kg");
            await _recipeRepository.InsertAsync(recipe, autoSave: true);

            const string orderNumber = "00001-20260801-0203";
            var orderLineId = await FireLineAsync(Guid.NewGuid(), branchId, productId, quantity: 2m, orderNumber);

            var afterFire = await _ingredientRepository.GetAsync(ingredient.Id);
            afterFire.CurrentStock.ShouldBe(92m); // 100 - 8

            _featureChecker.SetEnabled(InventoryFeatures.GroupName, false);
            try
            {
                await _voidedHandler.HandleEventAsync(new OrderLineVoidedEto
                {
                    OrderId = Guid.NewGuid(),
                    OrganizationUnitId = branchId,
                    OrderNumber = orderNumber,
                    OrderLineId = orderLineId,
                    Type = OrderLineStatus.Waste,
                    WasteReason = WasteReason.CookingError
                });
            }
            finally
            {
                _featureChecker.SetEnabled(InventoryFeatures.GroupName, true);
            }

            // Telafi hiç uygulanmadı - net stok Fire sonrasıyla aynı, yalnızca orijinal Sale kaydı var.
            var afterVoid = await _ingredientRepository.GetAsync(ingredient.Id);
            afterVoid.CurrentStock.ShouldBe(92m);

            var transactions = await _stockTransactionRepository.GetListAsync(x => x.OrderLineId == orderLineId);
            transactions.Count.ShouldBe(1);
        });
    }

    [Fact]
    public async Task HandleEventAsync_Should_Be_NoOp_When_Line_Was_Never_Fired()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var branchId = Guid.NewGuid();

            await Should.NotThrowAsync(() => _voidedHandler.HandleEventAsync(new OrderLineVoidedEto
            {
                OrderId = Guid.NewGuid(),
                OrganizationUnitId = branchId,
                OrderNumber = "00001-20260801-0202",
                OrderLineId = 999,
                Type = OrderLineStatus.Waste,
                WasteReason = WasteReason.Dropped
            }));
        });
    }
}
