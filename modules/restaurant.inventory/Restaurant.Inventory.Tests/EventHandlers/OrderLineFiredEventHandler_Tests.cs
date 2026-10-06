using Restaurant.Inventory.EventHandlers;
using Restaurant.Inventory.Entities;
using Restaurant.Inventory.Features;
using Restaurant.Inventory.Services;
using Restaurant.Inventory.Settings;
using Restaurant.Inventory.Tests.Fakes;
using Restaurant.Order.Etos;
using Restaurant.Products.Entities;
using Restaurant.Products.Enums;
using Restaurant.Recipes;
using Restaurant.Recipes.Features;
using Shouldly;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Volo.Abp;
using Volo.Abp.Domain.Repositories;
using Volo.Abp.Features;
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
    private readonly OrderLineAddedEventHandler _addedHandler;
    private readonly IRepository<Recipe, Guid> _recipeRepository;
    private readonly IRepository<IngredientDefinition, Guid> _definitionRepository;
    private readonly IRepository<Ingredient, Guid> _ingredientRepository;
    private readonly IRepository<StockTransaction, Guid> _stockTransactionRepository;
    private readonly IRepository<Product, Guid> _productRepository;
    private readonly IRepository<ProductVariant, Guid> _productVariantRepository;
    private readonly IRepository<ModifierGroup, Guid> _modifierGroupRepository;
    private readonly IRepository<ModifierOption, Guid> _modifierOptionRepository;
    private readonly IRepository<ProductComponent, Guid> _productComponentRepository;
    private readonly IRepository<OrderLineConsumptionPlan, Guid> _consumptionPlanRepository;
    private readonly ISettingManager _settingManager;
    private readonly FakeFeatureChecker _featureChecker;

    public OrderLineFiredEventHandler_Tests()
    {
        _handler = GetRequiredService<OrderLineFiredEventHandler>();
        _addedHandler = GetRequiredService<OrderLineAddedEventHandler>();
        _recipeRepository = GetRequiredService<IRepository<Recipe, Guid>>();
        _definitionRepository = GetRequiredService<IRepository<IngredientDefinition, Guid>>();
        _ingredientRepository = GetRequiredService<IRepository<Ingredient, Guid>>();
        _stockTransactionRepository = GetRequiredService<IRepository<StockTransaction, Guid>>();
        _productRepository = GetRequiredService<IRepository<Product, Guid>>();
        _productVariantRepository = GetRequiredService<IRepository<ProductVariant, Guid>>();
        _modifierGroupRepository = GetRequiredService<IRepository<ModifierGroup, Guid>>();
        _modifierOptionRepository = GetRequiredService<IRepository<ModifierOption, Guid>>();
        _productComponentRepository = GetRequiredService<IRepository<ProductComponent, Guid>>();
        _consumptionPlanRepository = GetRequiredService<IRepository<OrderLineConsumptionPlan, Guid>>();
        _settingManager = GetRequiredService<ISettingManager>();
        _featureChecker = (FakeFeatureChecker)GetRequiredService<IFeatureChecker>();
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

    /// <summary>
    /// bkz. REST-201: ProductConsumptionResolver artık gerçek bir Product satırı üzerinden
    /// StockMode okuyor - eskiden testler productId'yi opak bir Guid olarak kullanıp hiç Product
    /// satırı oluşturmuyordu, bu artık EntityNotFoundException'a yol açar. Varsayılan StockMode
    /// (Recipe) - reçete bazlı testlerin çoğu bunu kullanır.
    /// </summary>
    /// <summary>bkz. REST-203 - Product artık fiyatsız şemsiye kayıt; StockMode/Price artık varsayılan ProductVariant'ta - dönen Guid, o varyantın Id'sidir.</summary>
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

    /// <summary>bkz. REST-200/201/203 - doğrudan stok bağlantılı bir ürün varyantı (reçetesiz, ör. kola/su).</summary>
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

    /// <summary>bkz. REST-200/201/203 - stok hareketi olmayan bir ürün varyantı (ör. kuver, servis ücreti).</summary>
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
            var productId = await CreateProductAsync();
            var definition = await CreateDefinitionAsync();
            await CreateStockAsync(definition.Id, branchId, initialStock: 100);
            await CreateRecipeAsync(productId, definition.Id, quantityPerPortion: 2m); // tenant-geneli

            var eventData = CreateEventData(Guid.NewGuid(), branchId, new List<FiredOrderLineEto>
            {
                new() { OrderLineId = 1, ProductVariantId = productId, Quantity = 3m } // 3 porsiyon x 2kg = 6kg
            });

            await _handler.HandleEventAsync(eventData);

            var ingredient = (await _ingredientRepository.GetListAsync(
                x => x.IngredientDefinitionId == definition.Id && x.OrganizationUnitId == branchId)).Single();

            ingredient.CurrentStock.ShouldBe(94m); // 100 - 6
        });
    }

    /// <summary>bkz. REST-259/REST-260 - Inventory feature kapalıyken Order'ın olay dinleyicisi
    /// sessizce çalışmaya devam ETMEMELİ (bkz. OrderLineStockConsumptionService.ConsumeAsync guard'ı).</summary>
    [Fact]
    public async Task HandleEventAsync_Should_Not_Consume_Stock_When_Inventory_Feature_Disabled()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var branchId = Guid.NewGuid();
            var productId = await CreateProductAsync();
            var definition = await CreateDefinitionAsync();
            await CreateStockAsync(definition.Id, branchId, initialStock: 100);
            await CreateRecipeAsync(productId, definition.Id, quantityPerPortion: 2m);

            var eventData = CreateEventData(Guid.NewGuid(), branchId, new List<FiredOrderLineEto>
            {
                new() { OrderLineId = 1, ProductVariantId = productId, Quantity = 3m }
            });

            _featureChecker.SetEnabled(InventoryFeatures.GroupName, false);
            try
            {
                await _handler.HandleEventAsync(eventData);
            }
            finally
            {
                _featureChecker.SetEnabled(InventoryFeatures.GroupName, true);
            }

            var ingredient = (await _ingredientRepository.GetListAsync(
                x => x.IngredientDefinitionId == definition.Id && x.OrganizationUnitId == branchId)).Single();

            ingredient.CurrentStock.ShouldBe(100m); // hiç düşülmedi
        });
    }

    [Fact]
    public async Task HandleEventAsync_Should_Prefer_BranchSpecific_Recipe_Over_TenantWide()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var branchId = Guid.NewGuid();
            var productId = await CreateProductAsync();
            var definition = await CreateDefinitionAsync();
            await CreateStockAsync(definition.Id, branchId, initialStock: 100);

            await CreateRecipeAsync(productId, definition.Id, quantityPerPortion: 2m); // tenant-geneli
            await CreateRecipeAsync(productId, definition.Id, quantityPerPortion: 5m, organizationUnitIds: new[] { branchId }); // şubeye özel

            var eventData = CreateEventData(Guid.NewGuid(), branchId, new List<FiredOrderLineEto>
            {
                new() { OrderLineId = 1, ProductVariantId = productId, Quantity = 1m }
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
            var firstProductId = await CreateProductAsync();
            var secondProductId = await CreateProductAsync();
            var definition = await CreateDefinitionAsync();
            await CreateStockAsync(definition.Id, branchId, initialStock: 100);

            await CreateRecipeAsync(firstProductId, definition.Id, quantityPerPortion: 1m);
            await CreateRecipeAsync(secondProductId, definition.Id, quantityPerPortion: 2m);

            var eventData = CreateEventData(Guid.NewGuid(), branchId, new List<FiredOrderLineEto>
            {
                new() { OrderLineId = 1, ProductVariantId = firstProductId, Quantity = 2m },  // 2kg
                new() { OrderLineId = 2, ProductVariantId = secondProductId, Quantity = 3m }  // 6kg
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
            var firstProductId = await CreateProductAsync();
            var secondProductId = await CreateProductAsync();
            var definition = await CreateDefinitionAsync();
            await CreateStockAsync(definition.Id, branchId, initialStock: 100);

            await CreateRecipeAsync(firstProductId, definition.Id, quantityPerPortion: 1m);
            await CreateRecipeAsync(secondProductId, definition.Id, quantityPerPortion: 2m);

            var eventData = CreateEventData(Guid.NewGuid(), branchId, new List<FiredOrderLineEto>
            {
                new() { OrderLineId = 11, ProductVariantId = firstProductId, Quantity = 2m },  // 2kg
                new() { OrderLineId = 22, ProductVariantId = secondProductId, Quantity = 3m }  // 6kg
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

    #region REST-327 - açık sipariş reçete sürümünü dondurma

    [Fact]
    public async Task Line_Added_Should_Record_Recipe_Version_And_Resolved_Requirements_Idempotently()
    {
        await WithUnitOfWorkAsync(async () =>
            await _settingManager.SetForCurrentTenantAsync(
                InventorySettings.CaptureFrozenConsumptionPlans, "true"));

        try
        {
            await WithUnitOfWorkAsync(async () =>
            {
                var branchId = Guid.NewGuid();
                var orderId = Guid.NewGuid();
                var productVariantId = await CreateProductAsync();
                var definition = await CreateDefinitionAsync();
                var recipe = await CreateRecipeAsync(productVariantId, definition.Id, quantityPerPortion: 2m);
                var eventData = new OrderLineAddedEto
                {
                    OrderId = orderId,
                    OrganizationUnitId = branchId,
                    OrderLineId = 17,
                    ProductVariantId = productVariantId
                };

                await _addedHandler.HandleEventAsync(eventData);
                await _addedHandler.HandleEventAsync(eventData);

                var plans = await _consumptionPlanRepository.GetListAsync(
                    x => x.OrderId == orderId && x.OrderLineId == 17,
                    includeDetails: true);
                plans.Count.ShouldBe(1);
                plans[0].RecipeBindings.ShouldContain(x =>
                    x.RecipeId == recipe.Id && x.VersionNumber == recipe.CurrentVersionNumber);
                plans[0].Requirements.Single().IngredientDefinitionId.ShouldBe(definition.Id);
                plans[0].Requirements.Single().Quantity.ShouldBe(2m);
            });
        }
        finally
        {
            await WithUnitOfWorkAsync(async () =>
                await _settingManager.SetForCurrentTenantAsync(
                    InventorySettings.CaptureFrozenConsumptionPlans, "false"));
        }
    }

    [Fact]
    public async Task Line_Added_Should_Not_Record_A_Plan_When_Capture_Is_Disabled()
    {
        var orderId = Guid.NewGuid();
        await WithUnitOfWorkAsync(async () =>
        {
            await _settingManager.SetForCurrentTenantAsync(
                InventorySettings.CaptureFrozenConsumptionPlans, "false");

            await _addedHandler.HandleEventAsync(new OrderLineAddedEto
            {
                OrderId = orderId,
                OrganizationUnitId = Guid.NewGuid(),
                OrderLineId = 18,
                ProductVariantId = Guid.NewGuid()
            });

            (await _consumptionPlanRepository.GetListAsync(x => x.OrderId == orderId)).ShouldBeEmpty();
        });
    }

    [Fact]
    public async Task Frozen_Plan_Should_Win_Over_A_Later_Recipe_Change()
    {
        await WithUnitOfWorkAsync(async () =>
            await _settingManager.SetForCurrentTenantAsync(
                InventorySettings.UseFrozenConsumptionPlans, "true"));

        try
        {
            await WithUnitOfWorkAsync(async () =>
            {
                var branchId = Guid.NewGuid();
                var orderId = Guid.NewGuid();
                var productVariantId = await CreateProductAsync();
                var definition = await CreateDefinitionAsync();
                await CreateStockAsync(definition.Id, branchId, initialStock: 100m);
                var recipe = await CreateRecipeAsync(
                    productVariantId, definition.Id, quantityPerPortion: 2m);

                await _consumptionPlanRepository.InsertAsync(
                    new OrderLineConsumptionPlan(
                        Guid.NewGuid(), branchId, orderId, 23, productVariantId,
                        new[] { (recipe.Id, recipe.CurrentVersionNumber) },
                        new[] { (definition.Id, 2m, "kg") }),
                    autoSave: true);

                // Satır açıldıktan sonra canlı reçete 2 kg'dan 7 kg'a değişiyor.
                recipe.UpdateItem(definition.Id, 7m);
                await _recipeRepository.UpdateAsync(recipe, autoSave: true);

                await _handler.HandleEventAsync(CreateEventData(
                    orderId,
                    branchId,
                    new List<FiredOrderLineEto>
                    {
                        new()
                        {
                            OrderLineId = 23,
                            ProductVariantId = productVariantId,
                            Quantity = 3m
                        }
                    }));

                var stock = (await _ingredientRepository.GetListAsync(x =>
                    x.IngredientDefinitionId == definition.Id
                    && x.OrganizationUnitId == branchId)).Single();
                stock.CurrentStock.ShouldBe(94m); // 3 x donmuş 2 kg; güncel 7 kg değil.
            });
        }
        finally
        {
            await WithUnitOfWorkAsync(async () =>
                await _settingManager.SetForCurrentTenantAsync(
                    InventorySettings.UseFrozenConsumptionPlans, "false"));
        }
    }

    /// <summary>
    /// bkz. REST-341 (spec 0003, CB-6) - kutu satırı eklerken planı dondurur ve komuta ekler; merkez
    /// reçeteyi sonra değiştirir; bulut replay'de reçeteyi yeniden çözmez, kutunun planını kullanır.
    /// </summary>
    [Fact]
    public async Task Replay_Should_Use_The_Plan_Carried_From_The_Box_Not_The_Later_Recipe()
    {
        await SetFrozenPlanSettingsAsync("true");
        try
        {
            await WithUnitOfWorkAsync(async () =>
            {
                var branchId = Guid.NewGuid();
                var orderId = Guid.NewGuid();
                var productVariantId = await CreateProductAsync();
                var definition = await CreateDefinitionAsync();
                await CreateStockAsync(definition.Id, branchId, initialStock: 100m);
                var recipe = await CreateRecipeAsync(productVariantId, definition.Id, quantityPerPortion: 2m);
                var boxVersion = recipe.CurrentVersionNumber;

                // KUTU: satır eklenir (kutunun satır kimliği 31), plan komuta eklenir.
                IReadOnlyDictionary<string, System.Text.Json.JsonElement>? attachments;
                using (Restaurant.Shared.Sync.ReplayContext.CaptureAttachments())
                {
                    await _addedHandler.HandleEventAsync(new OrderLineAddedEto
                    {
                        OrderId = orderId, OrganizationUnitId = branchId, OrderLineId = 31, ProductVariantId = productVariantId
                    });
                    attachments = Restaurant.Shared.Sync.ReplayContext.CapturedAttachmentsSnapshot;
                }
                attachments.ShouldNotBeNull();

                // MERKEZ: satır açıldıktan sonra reçete 2 kg'dan 7 kg'a değişir.
                recipe.UpdateItem(definition.Id, 7m);
                await _recipeRepository.UpdateAsync(recipe, autoSave: true);

                // BULUT: aynı satır replay edilir (bulutun satır kimliği 41).
                using (ReplayScope(orderId, attachments))
                {
                    await _addedHandler.HandleEventAsync(new OrderLineAddedEto
                    {
                        OrderId = orderId, OrganizationUnitId = branchId, OrderLineId = 41, ProductVariantId = productVariantId
                    });
                }

                var cloudPlan = (await _consumptionPlanRepository.GetListAsync(
                    x => x.OrderId == orderId && x.OrderLineId == 41, includeDetails: true)).Single();
                cloudPlan.RecipeBindings.ShouldContain(x => x.RecipeId == recipe.Id && x.VersionNumber == boxVersion);
                cloudPlan.Requirements.Single().Quantity.ShouldBe(2m);

                await _handler.HandleEventAsync(CreateEventData(orderId, branchId, new List<FiredOrderLineEto>
                {
                    new() { OrderLineId = 41, ProductVariantId = productVariantId, Quantity = 3m }
                }));
                (await _ingredientRepository.GetListAsync(x =>
                        x.IngredientDefinitionId == definition.Id && x.OrganizationUnitId == branchId))
                    .Single().CurrentStock.ShouldBe(94m); // 3 x kutunun 2 kg'ı; güncel 7 kg değil.
            });
        }
        finally
        {
            await SetFrozenPlanSettingsAsync("false");
        }
    }

    /// <summary>
    /// bkz. REST-341 (spec 0003, CB-6b) - güncellenmemiş kutunun komutu eklenti taşımaz; replay
    /// reddedilmez, plan bugünkü gibi bulutun o anki reçetesiyle çözülür.
    /// </summary>
    [Fact]
    public async Task Replay_Without_A_Carried_Plan_Should_Resolve_The_Current_Recipe()
    {
        await SetFrozenPlanSettingsAsync("true");
        try
        {
            await WithUnitOfWorkAsync(async () =>
            {
                var branchId = Guid.NewGuid();
                var orderId = Guid.NewGuid();
                var productVariantId = await CreateProductAsync();
                var definition = await CreateDefinitionAsync();
                var recipe = await CreateRecipeAsync(productVariantId, definition.Id, quantityPerPortion: 2m);
                recipe.UpdateItem(definition.Id, 7m);
                await _recipeRepository.UpdateAsync(recipe, autoSave: true);

                using (ReplayScope(orderId, attachments: null))
                {
                    await _addedHandler.HandleEventAsync(new OrderLineAddedEto
                    {
                        OrderId = orderId, OrganizationUnitId = branchId, OrderLineId = 51, ProductVariantId = productVariantId
                    });
                }

                (await _consumptionPlanRepository.GetListAsync(
                        x => x.OrderId == orderId && x.OrderLineId == 51, includeDetails: true))
                    .Single().Requirements.Single().Quantity.ShouldBe(7m);
            });
        }
        finally
        {
            await SetFrozenPlanSettingsAsync("false");
        }
    }

    /// <summary>Kutudan gelen plan bulut satırının ürünüyle tutmazsa replay sessizce yanlış plana düşmez.</summary>
    [Fact]
    public async Task Replay_Should_Fail_When_The_Carried_Plan_Belongs_To_Another_Product()
    {
        await SetFrozenPlanSettingsAsync("true");
        try
        {
            await WithUnitOfWorkAsync(async () =>
            {
                var branchId = Guid.NewGuid();
                var orderId = Guid.NewGuid();
                var boxProductId = await CreateProductAsync();
                var cloudProductId = await CreateProductAsync();
                var definition = await CreateDefinitionAsync();
                await CreateRecipeAsync(boxProductId, definition.Id, quantityPerPortion: 2m);

                IReadOnlyDictionary<string, System.Text.Json.JsonElement>? attachments;
                using (Restaurant.Shared.Sync.ReplayContext.CaptureAttachments())
                {
                    await _addedHandler.HandleEventAsync(new OrderLineAddedEto
                    {
                        OrderId = orderId, OrganizationUnitId = branchId, OrderLineId = 61, ProductVariantId = boxProductId
                    });
                    attachments = Restaurant.Shared.Sync.ReplayContext.CapturedAttachmentsSnapshot;
                }

                using (ReplayScope(orderId, attachments))
                {
                    var exception = await Should.ThrowAsync<BusinessException>(() => _addedHandler.HandleEventAsync(
                        new OrderLineAddedEto
                        {
                            OrderId = orderId, OrganizationUnitId = branchId, OrderLineId = 71, ProductVariantId = cloudProductId
                        }));
                    exception.Code.ShouldBe(InventoryErrorCodes.ReplayConsumptionPlanMismatch);
                }
            });
        }
        finally
        {
            await SetFrozenPlanSettingsAsync("false");
        }
    }

    /// <summary>
    /// Plan artık kutudan geliyor; eksi miktarlı (stoğu "satış" adı altında artıracak) ya da birimi boş
    /// bir plan replay'de kabul edilmez.
    /// </summary>
    [Theory]
    [InlineData(-5, "kg", false, "NonPositiveQuantity")]
    [InlineData(0, "kg", false, "NonPositiveQuantity")]
    [InlineData(2, "", false, "EmptyUnit")]
    [InlineData(2, "kg", true, "EmptyIngredientDefinition")]
    public async Task Replay_Should_Reject_An_Invalid_Carried_Plan(decimal quantity, string unitCode, bool emptyDefinition, string reason)
    {
        await SetFrozenPlanSettingsAsync("true");
        try
        {
            await WithUnitOfWorkAsync(async () =>
            {
                var branchId = Guid.NewGuid();
                var orderId = Guid.NewGuid();
                var productVariantId = await CreateProductAsync();
                var definition = await CreateDefinitionAsync();
                var attachments = new Dictionary<string, System.Text.Json.JsonElement>
                {
                    [OrderLineAddedEventHandler.PlanAttachmentKey] = System.Text.Json.JsonSerializer.SerializeToElement(new[]
                    {
                        new
                        {
                            productVariantId,
                            recipeBindings = Array.Empty<object>(),
                            requirements = new[] { new { ingredientDefinitionId = emptyDefinition ? Guid.Empty : definition.Id, quantity, unitCode } }
                        }
                    })
                };

                using (ReplayScope(orderId, attachments))
                {
                    var exception = await Should.ThrowAsync<BusinessException>(() => _addedHandler.HandleEventAsync(
                        new OrderLineAddedEto
                        {
                            OrderId = orderId, OrganizationUnitId = branchId, OrderLineId = 81, ProductVariantId = productVariantId
                        }));
                    exception.Code.ShouldBe(InventoryErrorCodes.ReplayConsumptionPlanInvalid);
                    exception.Data["Reason"].ShouldBe(reason);
                }

                (await _consumptionPlanRepository.GetListAsync(x => x.OrderId == orderId)).ShouldBeEmpty();
            });
        }
        finally
        {
            await SetFrozenPlanSettingsAsync("false");
        }
    }

    private async Task SetFrozenPlanSettingsAsync(string value)
    {
        await WithUnitOfWorkAsync(async () =>
        {
            await _settingManager.SetForCurrentTenantAsync(InventorySettings.CaptureFrozenConsumptionPlans, value);
            await _settingManager.SetForCurrentTenantAsync(InventorySettings.UseFrozenConsumptionPlans, value);
        });
    }

    private IDisposable ReplayScope(Guid aggregateId, IReadOnlyDictionary<string, System.Text.Json.JsonElement>? attachments) =>
        GetRequiredService<Restaurant.Shared.Sync.IReplayContext>().Change(new Restaurant.Shared.Sync.ReplayOperation(
            Guid.NewGuid(), aggregateId, DateTime.Now, System.Text.Json.JsonSerializer.SerializeToElement(new { }), attachments));

    #endregion

    #region Alt reçeteler (REST-174)

    /// <summary>
    /// Phantom (IsStockTracked=false) bir alt reçete satışta KENDİ bileşenlerine ÖZYİNELEMELİ
    /// olarak patlatılır - ara ürünün kendi stok kartı yoktur, yalnızca bileşenleri (burada
    /// domates) düşer.
    /// </summary>
    [Fact]
    public async Task HandleEventAsync_Should_Expand_Phantom_SubRecipe_Into_Component_Stock_Consumption()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var branchId = Guid.NewGuid();
            var sauceProductId = Guid.NewGuid();
            var pizzaProductId = await CreateProductAsync();

            var tomatoDefinition = await CreateDefinitionAsync();
            await CreateStockAsync(tomatoDefinition.Id, branchId, initialStock: 100);

            // Sos reçetesi: 1 "parti" (PortionSize=1) = 2kg domates.
            var sauceRecipe = new Recipe(Guid.NewGuid(), sauceProductId, portionSize: 1, portionUnit: "pcs");
            sauceRecipe.AddItem(tomatoDefinition.Id, 2m, "kg");
            await _recipeRepository.InsertAsync(sauceRecipe, autoSave: true);

            // Pizza reçetesi: pizza başına yarım sos partisi (phantom - sauceRecipe'nin
            // OutputIngredientDefinitionId'si yok, bileşenine patlar - bkz. REST-202).
            var pizzaRecipe = new Recipe(Guid.NewGuid(), pizzaProductId, portionSize: 1);
            pizzaRecipe.AddSubRecipe(sauceRecipe.Id, quantity: 0.5m);
            await _recipeRepository.InsertAsync(pizzaRecipe, autoSave: true);

            var eventData = CreateEventData(Guid.NewGuid(), branchId, new List<FiredOrderLineEto>
            {
                new() { OrderLineId = 1, ProductVariantId = pizzaProductId, Quantity = 2m } // 2 pizza * 0.5 sos partisi = 1 sos partisi = 2kg domates
            });

            await _handler.HandleEventAsync(eventData);

            var ingredient = (await _ingredientRepository.GetListAsync(
                x => x.IngredientDefinitionId == tomatoDefinition.Id && x.OrganizationUnitId == branchId)).Single();

            ingredient.CurrentStock.ShouldBe(98m); // 100 - 2
        });
    }

    /// <summary>
    /// Stoklanan (IsStockTracked=true) bir alt reçete satışta ara ürünün KENDİ stok kartından
    /// düşer - bileşenlerine (domates) HİÇ dokunulmaz. Bu ayrım olmadan malzeme çift tüketilirdi.
    /// </summary>
    [Fact]
    public async Task HandleEventAsync_Should_Consume_StockTracked_SubRecipe_Own_Stock_Not_Its_Components()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var branchId = Guid.NewGuid();
            var pizzaProductId = await CreateProductAsync();

            var tomatoDefinition = await CreateDefinitionAsync();
            await CreateStockAsync(tomatoDefinition.Id, branchId, initialStock: 100);

            // Ara ürünün kendi stok kartı (bkz. REST-175 - üretim emriyle doldurulacak, burada elle).
            var sauceIntermediateDefinition = await CreateDefinitionAsync();
            await CreateStockAsync(sauceIntermediateDefinition.Id, branchId, initialStock: 50);

            // bkz. REST-202: stoklanan alt reçete artık ayrı bir sauceProductId taşımaz - reçetenin
            // ÇIKTISI doğrudan ara ürün tanımıdır (OutputProductId ile aynı anda dolu olamaz).
            var sauceRecipe = new Recipe(Guid.NewGuid(), outputProductVariantId: null, portionSize: 1, portionUnit: "kg");
            sauceRecipe.AddItem(tomatoDefinition.Id, 2m, "kg");
            sauceRecipe.SetOutputIngredientDefinition(sauceIntermediateDefinition.Id);
            await _recipeRepository.InsertAsync(sauceRecipe, autoSave: true);

            var pizzaRecipe = new Recipe(Guid.NewGuid(), pizzaProductId, portionSize: 1);
            pizzaRecipe.AddSubRecipe(sauceRecipe.Id, quantity: 3m);
            await _recipeRepository.InsertAsync(pizzaRecipe, autoSave: true);

            var eventData = CreateEventData(Guid.NewGuid(), branchId, new List<FiredOrderLineEto>
            {
                new() { OrderLineId = 1, ProductVariantId = pizzaProductId, Quantity = 2m } // 2 pizza * 3kg = 6kg stoklu sos
            });

            await _handler.HandleEventAsync(eventData);

            var tomatoIngredient = (await _ingredientRepository.GetListAsync(
                x => x.IngredientDefinitionId == tomatoDefinition.Id && x.OrganizationUnitId == branchId)).Single();
            var sauceIngredient = (await _ingredientRepository.GetListAsync(
                x => x.IngredientDefinitionId == sauceIntermediateDefinition.Id && x.OrganizationUnitId == branchId)).Single();

            tomatoIngredient.CurrentStock.ShouldBe(100m); // bileşen HİÇ düşmedi
            sauceIngredient.CurrentStock.ShouldBe(44m); // 50 - 6 (ara ürünün kendisi düştü)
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
            var productId = await CreateProductAsync();
            var eventData = CreateEventData(orderId, branchId, new List<FiredOrderLineEto>
            {
                new() { OrderLineId = 1, ProductVariantId = productId, Quantity = 1m } // hiç reçetesi yok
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
                var productId = await CreateProductAsync();
                var eventData = CreateEventData(orderId, branchId, new List<FiredOrderLineEto>
                {
                    new() { OrderLineId = 1, ProductVariantId = productId, Quantity = 1m }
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

    /// <summary>bkz. REST-262 - ProductConsumptionResolver, Recipe feature kapalıyken reçete
    /// sorgulamak yerine "aktif reçete bulunamadı" ile AYNI karara (HandleMissingRecipeAsync)
    /// yönlendiriyor - bunu, YUKARIDAKİ testle AYNI hata kodunu üreterek kanıtlar (yeni bir
    /// davranış dalı DEĞİL, RejectSaleWithoutRecipe ayarı burada da aynen geçerli).</summary>
    [Fact]
    public async Task HandleEventAsync_Should_Throw_When_Recipe_Feature_Disabled_And_RejectPolicy_Enabled()
    {
        await WithUnitOfWorkAsync(async () =>
            await _settingManager.SetForCurrentTenantAsync(InventorySettings.RejectSaleWithoutRecipe, "true"));

        _featureChecker.SetEnabled(RecipeFeatures.GroupName, false);
        try
        {
            await WithUnitOfWorkAsync(async () =>
            {
                var branchId = Guid.NewGuid();
                var orderId = Guid.NewGuid();
                var productId = await CreateProductAsync();
                var definition = await CreateDefinitionAsync();
                await CreateStockAsync(definition.Id, branchId, initialStock: 100);
                await CreateRecipeAsync(productId, definition.Id, quantityPerPortion: 2m); // Recipe kapalıyken bu ASLA sorgulanmamalı.

                var eventData = CreateEventData(orderId, branchId, new List<FiredOrderLineEto>
                {
                    new() { OrderLineId = 1, ProductVariantId = productId, Quantity = 1m }
                });

                var exception = await Record.ExceptionAsync(() => _handler.HandleEventAsync(eventData));

                exception.ShouldNotBeNull();
                exception.ShouldBeOfType<BusinessException>();
                ((BusinessException)exception).Code.ShouldBe(InventoryErrorCodes.ProductHasNoActiveRecipeForSale);

                var ingredient = (await _ingredientRepository.GetListAsync(
                    x => x.IngredientDefinitionId == definition.Id && x.OrganizationUnitId == branchId)).Single();
                ingredient.CurrentStock.ShouldBe(100m); // hiç düşülmedi
            });
        }
        finally
        {
            _featureChecker.SetEnabled(RecipeFeatures.GroupName, true);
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
            var productId = await CreateProductAsync();
            var definition = await CreateDefinitionAsync();
            await CreateStockAsync(definition.Id, branchId, initialStock: 1); // çok az stok
            await CreateRecipeAsync(productId, definition.Id, quantityPerPortion: 5m);

            var eventData = CreateEventData(Guid.NewGuid(), branchId, new List<FiredOrderLineEto>
            {
                new() { OrderLineId = 1, ProductVariantId = productId, Quantity = 1m }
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
            var sufficientProductId = await CreateProductAsync();
            var insufficientProductId = await CreateProductAsync();
            var sufficientDefinition = await CreateDefinitionAsync();
            var insufficientDefinition = await CreateDefinitionAsync();
            await CreateStockAsync(sufficientDefinition.Id, branchId, initialStock: 100);
            await CreateStockAsync(insufficientDefinition.Id, branchId, initialStock: 1);
            await CreateRecipeAsync(sufficientProductId, sufficientDefinition.Id, quantityPerPortion: 1m);
            await CreateRecipeAsync(insufficientProductId, insufficientDefinition.Id, quantityPerPortion: 5m);

            var eventData = CreateEventData(Guid.NewGuid(), branchId, new List<FiredOrderLineEto>
            {
                new() { OrderLineId = 1, ProductVariantId = sufficientProductId, Quantity = 1m },
                new() { OrderLineId = 2, ProductVariantId = insufficientProductId, Quantity = 1m }
            });

            await Should.ThrowAsync<BusinessException>(() => _handler.HandleEventAsync(eventData));

            var sufficientIngredient = (await _ingredientRepository.GetListAsync(
                x => x.IngredientDefinitionId == sufficientDefinition.Id && x.OrganizationUnitId == branchId)).Single();

            sufficientIngredient.CurrentStock.ShouldBe(100m); // hiç dokunulmamalı
        });
    }

    #endregion

    #region Modifier Grupları (REST-183)

    /// <summary>bkz. REST-183 - tek opsiyonlu bir grup oluşturup opsiyonun Id'sini döner (grubun ürüne atanmış olması burada ÖNEMLİ DEĞİL - resolver yalnızca SelectedModifierOptionIds ile eşleşen opsiyonu arar, ürün ataması OrderManager'ın seçim DOĞRULAMASI için gerekli, resolver'ın KENDİSİ için değil).</summary>
    private async Task<Guid> CreateModifierOptionAsync(params (Guid IngredientDefinitionId, decimal DeltaQuantity, string UnitCode)[] deltas)
    {
        var group = new ModifierGroup(
            Guid.NewGuid(), $"Group-{Guid.NewGuid():N}", $"MG-{Guid.NewGuid():N}".Substring(0, 15),
            isRequired: false, Restaurant.Products.Enums.ModifierSelectionType.Multi);
        await _modifierGroupRepository.InsertAsync(group, autoSave: true);

        var option = new ModifierOption(
            Guid.NewGuid(),
            group.Id,
            "Test Option",
            ingredientDeltas: deltas.Select(d => new Restaurant.Products.Entities.ModifierIngredientDelta(d.IngredientDefinitionId, d.DeltaQuantity, d.UnitCode)));
        await _modifierOptionRepository.InsertAsync(option, autoSave: true);

        return option.Id;
    }

    [Fact]
    public async Task HandleEventAsync_Should_Add_Modifier_Ingredient_Delta_On_Top_Of_Recipe()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var branchId = Guid.NewGuid();
            var productId = await CreateProductAsync();
            var tomatoDefinition = await CreateDefinitionAsync();
            await CreateStockAsync(tomatoDefinition.Id, branchId, initialStock: 100);
            await CreateRecipeAsync(productId, tomatoDefinition.Id, quantityPerPortion: 2m); // reçete: 2kg/porsiyon

            var extraTomatoOptionId = await CreateModifierOptionAsync((tomatoDefinition.Id, 1m, "kg")); // +1kg delta

            var eventData = CreateEventData(Guid.NewGuid(), branchId, new List<FiredOrderLineEto>
            {
                new()
                {
                    OrderLineId = 1, ProductVariantId = productId, Quantity = 1m,
                    SelectedModifierOptionIds = new List<Guid> { extraTomatoOptionId }
                }
            });

            await _handler.HandleEventAsync(eventData);

            var ingredient = (await _ingredientRepository.GetListAsync(
                x => x.IngredientDefinitionId == tomatoDefinition.Id && x.OrganizationUnitId == branchId)).Single();

            ingredient.CurrentStock.ShouldBe(97m); // 100 - (2 + 1)
        });
    }

    [Fact]
    public async Task HandleEventAsync_Should_Clamp_Reduction_Delta_At_Zero_Instead_Of_Going_Negative()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var branchId = Guid.NewGuid();
            var productId = await CreateProductAsync();
            var tomatoDefinition = await CreateDefinitionAsync();
            await CreateStockAsync(tomatoDefinition.Id, branchId, initialStock: 100);
            await CreateRecipeAsync(productId, tomatoDefinition.Id, quantityPerPortion: 2m); // reçete: yalnızca 2kg/porsiyon var

            var noTomatoOptionId = await CreateModifierOptionAsync((tomatoDefinition.Id, -5m, "kg")); // reçetede olandan FAZLA azaltma

            var eventData = CreateEventData(Guid.NewGuid(), branchId, new List<FiredOrderLineEto>
            {
                new()
                {
                    OrderLineId = 1, ProductVariantId = productId, Quantity = 1m,
                    SelectedModifierOptionIds = new List<Guid> { noTomatoOptionId }
                }
            });

            await _handler.HandleEventAsync(eventData);

            var ingredient = (await _ingredientRepository.GetListAsync(
                x => x.IngredientDefinitionId == tomatoDefinition.Id && x.OrganizationUnitId == branchId)).Single();

            ingredient.CurrentStock.ShouldBe(100m); // hiç düşmedi (2-5 clamp'lendi -> 0, tüketim yok)

            var transactions = await _stockTransactionRepository.GetListAsync(
                x => x.Type == StockTransactionType.Sale);
            transactions.ShouldBeEmpty();
        });
    }

    [Fact]
    public async Task HandleEventAsync_Should_Treat_Reduction_Delta_As_NoOp_When_Ingredient_Not_In_Recipe()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var branchId = Guid.NewGuid();
            var productId = await CreateProductAsync();
            var tomatoDefinition = await CreateDefinitionAsync();
            var unrelatedDefinition = await CreateDefinitionAsync(); // reçetede HİÇ yok
            await CreateStockAsync(tomatoDefinition.Id, branchId, initialStock: 100);
            await CreateStockAsync(unrelatedDefinition.Id, branchId, initialStock: 50);
            await CreateRecipeAsync(productId, tomatoDefinition.Id, quantityPerPortion: 2m);

            var reduceUnrelatedOptionId = await CreateModifierOptionAsync((unrelatedDefinition.Id, -3m, "kg"));

            var eventData = CreateEventData(Guid.NewGuid(), branchId, new List<FiredOrderLineEto>
            {
                new()
                {
                    OrderLineId = 1, ProductVariantId = productId, Quantity = 1m,
                    SelectedModifierOptionIds = new List<Guid> { reduceUnrelatedOptionId }
                }
            });

            await _handler.HandleEventAsync(eventData);

            var unrelatedIngredient = (await _ingredientRepository.GetListAsync(
                x => x.IngredientDefinitionId == unrelatedDefinition.Id && x.OrganizationUnitId == branchId)).Single();

            unrelatedIngredient.CurrentStock.ShouldBe(50m); // no-op - reçetede olmayan malzeme negatife düşürülemez
        });
    }

    [Fact]
    public async Task HandleEventAsync_Should_Add_New_Ingredient_Line_For_Positive_Delta_Not_In_Recipe()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var branchId = Guid.NewGuid();
            var productId = await CreateProductAsync();
            var tomatoDefinition = await CreateDefinitionAsync();
            var cheeseDefinition = await CreateDefinitionAsync(); // reçetede yok, sadece modifier ekliyor
            await CreateStockAsync(tomatoDefinition.Id, branchId, initialStock: 100);
            await CreateStockAsync(cheeseDefinition.Id, branchId, initialStock: 20);
            await CreateRecipeAsync(productId, tomatoDefinition.Id, quantityPerPortion: 2m);

            var extraCheeseOptionId = await CreateModifierOptionAsync((cheeseDefinition.Id, 0.5m, "kg"));

            var eventData = CreateEventData(Guid.NewGuid(), branchId, new List<FiredOrderLineEto>
            {
                new()
                {
                    OrderLineId = 1, ProductVariantId = productId, Quantity = 2m, // 2 adet -> 2 * 0.5 = 1kg peynir
                    SelectedModifierOptionIds = new List<Guid> { extraCheeseOptionId }
                }
            });

            await _handler.HandleEventAsync(eventData);

            var cheeseIngredient = (await _ingredientRepository.GetListAsync(
                x => x.IngredientDefinitionId == cheeseDefinition.Id && x.OrganizationUnitId == branchId)).Single();

            cheeseIngredient.CurrentStock.ShouldBe(19m); // 20 - 1
        });
    }

    #endregion

    #region Doğrudan stok bağlantısı / stok hareketi yok (REST-200/201)

    /// <summary>bkz. REST-200/201: DirectStockLink bir ürün reçetesiz doğrudan kendi stok kaleminden düşer.</summary>
    [Fact]
    public async Task HandleEventAsync_Should_Consume_DirectStockLink_Product_Without_Recipe()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var branchId = Guid.NewGuid();
            var colaDefinition = await CreateDefinitionAsync();
            await CreateStockAsync(colaDefinition.Id, branchId, initialStock: 100);

            var colaProductId = await CreateDirectStockLinkProductAsync(colaDefinition.Id, quantity: 1m, unitCode: "kg");

            var eventData = CreateEventData(Guid.NewGuid(), branchId, new List<FiredOrderLineEto>
            {
                new() { OrderLineId = 1, ProductVariantId = colaProductId, Quantity = 5m } // 5 kola * 1kg = 5kg
            });

            await _handler.HandleEventAsync(eventData);

            var ingredient = (await _ingredientRepository.GetListAsync(
                x => x.IngredientDefinitionId == colaDefinition.Id && x.OrganizationUnitId == branchId)).Single();

            ingredient.CurrentStock.ShouldBe(95m); // 100 - 5
        });
    }

    /// <summary>
    /// bkz. REST-341 (spec 0003, CB-7) - kutunun katalog kopyasında stoğa doğrudan bağlı varyantın
    /// stok kalemi boş gelebiliyordu; tüketim sunucu hatasıyla (null.Value) çöküyordu. Boş bağlantı
    /// anlaşılır bir iş hatası vermeli.
    /// </summary>
    [Fact]
    public async Task HandleEventAsync_Should_Return_Business_Error_When_DirectStockLink_Has_No_Stock_Item()
    {
        var branchId = Guid.NewGuid();
        Guid pepsiVariantId = default;
        await WithUnitOfWorkAsync(async () =>
        {
            var definition = await CreateDefinitionAsync();
            pepsiVariantId = await CreateDirectStockLinkProductAsync(definition.Id, quantity: 1m, unitCode: "kg");
        });
        await ClearStockLinkAsync(pepsiVariantId);

        await WithUnitOfWorkAsync(async () =>
        {
            var exception = await Should.ThrowAsync<BusinessException>(() => _handler.HandleEventAsync(
                CreateEventData(Guid.NewGuid(), branchId, new List<FiredOrderLineEto>
                {
                    new() { OrderLineId = 1, ProductVariantId = pepsiVariantId, Quantity = 1m }
                })));

            exception.Code.ShouldBe("Inventory:ProductVariantStockLinkMissing");
            exception.Data["ProductVariantId"].ShouldBe(pepsiVariantId);
        });
    }

    /// <summary>bkz. REST-341 - sahadaki hata bir menünün bileşeninden geldi ("Pepsi 330 ml").</summary>
    [Fact]
    public async Task HandleEventAsync_Should_Return_Business_Error_When_Menu_Component_Has_No_Stock_Item()
    {
        var branchId = Guid.NewGuid();
        Guid menuVariantId = default, pepsiVariantId = default;
        await WithUnitOfWorkAsync(async () =>
        {
            var definition = await CreateDefinitionAsync();
            pepsiVariantId = await CreateDirectStockLinkProductAsync(definition.Id, quantity: 1m, unitCode: "kg");
            menuVariantId = await CreateCompositeProductAsync();
            await AddComponentAsync(menuVariantId, pepsiVariantId, quantity: 1m);
        });
        await ClearStockLinkAsync(pepsiVariantId);

        await WithUnitOfWorkAsync(async () =>
        {
            var exception = await Should.ThrowAsync<BusinessException>(() => _handler.HandleEventAsync(
                CreateEventData(Guid.NewGuid(), branchId, new List<FiredOrderLineEto>
                {
                    new() { OrderLineId = 1, ProductVariantId = menuVariantId, Quantity = 1m }
                })));

            exception.Code.ShouldBe("Inventory:ProductVariantStockLinkMissing");
            exception.Data["ProductVariantId"].ShouldBe(pepsiVariantId);
        });
    }

    /// <summary>Kutunun katalog kopyasındaki durumu taklit eder: mod doğrudan bağlı, stok kalemi yok.</summary>
    private async Task ClearStockLinkAsync(Guid variantId)
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var query = await _productVariantRepository.GetQueryableAsync();
            await Microsoft.EntityFrameworkCore.EntityFrameworkQueryableExtensions.ExecuteUpdateAsync(
                query.Where(v => v.Id == variantId),
                update => update
                    .SetProperty(v => v.StockIngredientDefinitionId, (Guid?)null)
                    .SetProperty(v => v.StockQuantity, (decimal?)null)
                    .SetProperty(v => v.StockUnitCode, (string?)null));
        });
    }

    /// <summary>bkz. REST-200/201: None modundaki bir ürün satıldığında hiçbir stok hareketi oluşmamalı ve uyarı da loglanmamalı (bilinçli bir tercih, hata DEĞİL).</summary>
    [Fact]
    public async Task HandleEventAsync_Should_Not_Create_Any_StockTransaction_For_None_Mode_Product()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var branchId = Guid.NewGuid();
            var kuverProductId = await CreateNoneModeProductAsync();

            var eventData = CreateEventData(Guid.NewGuid(), branchId, new List<FiredOrderLineEto>
            {
                new() { OrderLineId = 1, ProductVariantId = kuverProductId, Quantity = 4m }
            });

            await Should.NotThrowAsync(() => _handler.HandleEventAsync(eventData));

            var transactions = await _stockTransactionRepository.GetListAsync(x => x.Type == StockTransactionType.Sale);
            transactions.ShouldBeEmpty();
        });
    }

    #endregion

    #region Kombo (REST-184)

    private async Task<Guid> CreateCompositeProductAsync()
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
        variant.SetStockMode(ProductStockMode.Composite, null, null, null);
        await _productVariantRepository.InsertAsync(variant, autoSave: true);
        return variant.Id;
    }

    private async Task AddComponentAsync(Guid compositeVariantId, Guid componentVariantId, decimal quantity)
    {
        var component = new ProductComponent(Guid.NewGuid(), compositeVariantId, componentVariantId, quantity);
        await _productComponentRepository.InsertAsync(component, autoSave: true);
    }

    [Fact]
    public async Task HandleEventAsync_Should_Sum_DirectStockLink_Components_Scaled_By_Order_Quantity()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var branchId = Guid.NewGuid();
            var beefDefinition = await CreateDefinitionAsync();
            var potatoDefinition = await CreateDefinitionAsync();
            await CreateStockAsync(beefDefinition.Id, branchId, initialStock: 100);
            await CreateStockAsync(potatoDefinition.Id, branchId, initialStock: 100);

            var burgerVariantId = await CreateDirectStockLinkProductAsync(beefDefinition.Id, quantity: 0.2m, unitCode: "kg");
            var friesVariantId = await CreateDirectStockLinkProductAsync(potatoDefinition.Id, quantity: 0.15m, unitCode: "kg");

            var comboVariantId = await CreateCompositeProductAsync();
            await AddComponentAsync(comboVariantId, burgerVariantId, quantity: 1m);
            await AddComponentAsync(comboVariantId, friesVariantId, quantity: 2m);

            var eventData = CreateEventData(Guid.NewGuid(), branchId, new List<FiredOrderLineEto>
            {
                new() { OrderLineId = 1, ProductVariantId = comboVariantId, Quantity = 3m } // 3 kombo
            });

            await _handler.HandleEventAsync(eventData);

            var beefIngredient = (await _ingredientRepository.GetListAsync(
                x => x.IngredientDefinitionId == beefDefinition.Id && x.OrganizationUnitId == branchId)).Single();
            var potatoIngredient = (await _ingredientRepository.GetListAsync(
                x => x.IngredientDefinitionId == potatoDefinition.Id && x.OrganizationUnitId == branchId)).Single();

            beefIngredient.CurrentStock.ShouldBe(99.4m); // 100 - (3 * 1 * 0.2)
            potatoIngredient.CurrentStock.ShouldBe(99.1m); // 100 - (3 * 2 * 0.15)
        });
    }

    [Fact]
    public async Task HandleEventAsync_Should_Recursively_Expand_Recipe_Mode_Component()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var branchId = Guid.NewGuid();
            var beefDefinition = await CreateDefinitionAsync();
            await CreateStockAsync(beefDefinition.Id, branchId, initialStock: 100);

            var burgerVariantId = await CreateProductAsync(); // varsayılan StockMode=Recipe
            await CreateRecipeAsync(burgerVariantId, beefDefinition.Id, quantityPerPortion: 0.3m);

            var comboVariantId = await CreateCompositeProductAsync();
            await AddComponentAsync(comboVariantId, burgerVariantId, quantity: 2m); // kombo başına 2 burger

            var eventData = CreateEventData(Guid.NewGuid(), branchId, new List<FiredOrderLineEto>
            {
                new() { OrderLineId = 1, ProductVariantId = comboVariantId, Quantity = 1m } // 1 kombo
            });

            await _handler.HandleEventAsync(eventData);

            var beefIngredient = (await _ingredientRepository.GetListAsync(
                x => x.IngredientDefinitionId == beefDefinition.Id && x.OrganizationUnitId == branchId)).Single();

            beefIngredient.CurrentStock.ShouldBe(99.4m); // 100 - (1 kombo * 2 burger * 0.3kg)
        });
    }

    [Fact]
    public async Task HandleEventAsync_Should_Resolve_Nested_Composite_Two_Levels_Deep()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var branchId = Guid.NewGuid();
            var sauceDefinition = await CreateDefinitionAsync();
            await CreateStockAsync(sauceDefinition.Id, branchId, initialStock: 100);

            var sauceVariantId = await CreateDirectStockLinkProductAsync(sauceDefinition.Id, quantity: 0.1m, unitCode: "kg");

            var innerComboVariantId = await CreateCompositeProductAsync(); // "İkili Sos Paketi"
            await AddComponentAsync(innerComboVariantId, sauceVariantId, quantity: 2m);

            var outerComboVariantId = await CreateCompositeProductAsync(); // "Aile Menüsü" - içinde İkili Sos Paketi var
            await AddComponentAsync(outerComboVariantId, innerComboVariantId, quantity: 1m);

            var eventData = CreateEventData(Guid.NewGuid(), branchId, new List<FiredOrderLineEto>
            {
                new() { OrderLineId = 1, ProductVariantId = outerComboVariantId, Quantity = 1m }
            });

            await _handler.HandleEventAsync(eventData);

            var sauceIngredient = (await _ingredientRepository.GetListAsync(
                x => x.IngredientDefinitionId == sauceDefinition.Id && x.OrganizationUnitId == branchId)).Single();

            sauceIngredient.CurrentStock.ShouldBe(99.8m); // 100 - (1 * 1 * 2 * 0.1)
        });
    }

    /// <summary>
    /// bkz. REST-184 - ProductVariantsAppService.SetComponentsAsync yazma-zamanında dairesel
    /// referansı reddeder; bu test resolver'ın KENDİ (runtime) korumasını, doğrulamayı BYPASS
    /// EDEREK repository'ye DOĞRUDAN dairesel veri yazıp izole doğrular - Recipe'nin "sessiz son
    /// savunma hattı, satış akışını bloke etme" felsefesiyle AYNI.
    /// </summary>
    [Fact]
    public async Task HandleEventAsync_Should_Not_Throw_On_Circular_Composite_Reference()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var branchId = Guid.NewGuid();
            var variantAId = await CreateCompositeProductAsync();
            var variantBId = await CreateCompositeProductAsync();

            await AddComponentAsync(variantAId, variantBId, quantity: 1m);
            await AddComponentAsync(variantBId, variantAId, quantity: 1m); // dairesel - validasyonu bypass ederek doğrudan repository'ye yazıldı

            var eventData = CreateEventData(Guid.NewGuid(), branchId, new List<FiredOrderLineEto>
            {
                new() { OrderLineId = 1, ProductVariantId = variantAId, Quantity = 1m }
            });

            await Should.NotThrowAsync(() => _handler.HandleEventAsync(eventData));
        });
    }

    [Fact]
    public async Task HandleEventAsync_Should_Not_Throw_When_Composite_Chain_Exceeds_Max_Depth()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var branchId = Guid.NewGuid();
            var beefDefinition = await CreateDefinitionAsync();
            await CreateStockAsync(beefDefinition.Id, branchId, initialStock: 100);

            // Zincir: v0 -> v1 -> v2 -> v3 -> v4 -> v5 -> v6 (7 seviye, maxDepth=5'i aşıyor)
            var leafVariantId = await CreateDirectStockLinkProductAsync(beefDefinition.Id, quantity: 1m, unitCode: "kg");

            var previousId = leafVariantId;
            Guid topVariantId = default;
            for (var i = 0; i < 7; i++)
            {
                var currentId = await CreateCompositeProductAsync();
                await AddComponentAsync(currentId, previousId, quantity: 1m);
                previousId = currentId;
                topVariantId = currentId;
            }

            var eventData = CreateEventData(Guid.NewGuid(), branchId, new List<FiredOrderLineEto>
            {
                new() { OrderLineId = 1, ProductVariantId = topVariantId, Quantity = 1m }
            });

            await Should.NotThrowAsync(() => _handler.HandleEventAsync(eventData));

            // Derinlik aşıldığı için en dipteki yaprağa hiç ulaşılamaz - stok DEĞİŞMEMELİ.
            var beefIngredient = (await _ingredientRepository.GetListAsync(
                x => x.IngredientDefinitionId == beefDefinition.Id && x.OrganizationUnitId == branchId)).Single();
            beefIngredient.CurrentStock.ShouldBe(100m);
        });
    }

    #endregion
}
