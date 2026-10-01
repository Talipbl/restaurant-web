using System;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.Extensions.DependencyInjection;
using Restaurant.Inventory;
using Restaurant.Inventory.Entities;
using Restaurant.Order.Dtos;
using Restaurant.Order.Etos;
using Restaurant.Order.Services;
using Restaurant.Products.Entities;
using Restaurant.Products.Enums;
using Restaurant.Recipes;
using Restaurant.Shared.Organizations;
using Shouldly;
using Volo.Abp;
using Volo.Abp.Domain.Repositories;
using Volo.Abp.EventBus.Local;
using Volo.Abp.Identity;
using Volo.Abp.Uow;
using Xunit;
using OrderEntity = Restaurant.Order.Entities.Order;

namespace Restaurant.Order.Tests.ApplicationServices;

/// <summary>
/// OrderAppService'in satır yaşam döngüsü Etos'larını (OrderLineFiredEto/OrderLineVoidedEto/
/// OrderCancelledEto) gerçekten yayınladığını ve bu yayınlamanın onUnitOfWorkComplete:false ile
/// SENKRON olduğunu (UOW commit'ini beklemeden hemen dispatch edildiğini) doğrular (bkz.
/// REST-103/104/130/137). Close() artık hiçbir event yayınlamaz - stok düşümü mutfağa gönderme
/// anında (Fire) zaten yapılmış olur.
/// </summary>
public class OrderAppService_EventPublishing_Tests : OrderIntegrationTestBase
{
    private readonly IOrderAppService _orderAppService;
    private readonly OrderManager _orderManager;
    private readonly IRepository<OrganizationUnit, Guid> _organizationUnitRepository;
    private readonly IRepository<OrderEntity, Guid> _orderRepository;
    private readonly IRepository<Product, Guid> _productRepository;
    private readonly IRepository<ProductVariant, Guid> _productVariantRepository;
    private readonly IRepository<ProductOrganizationUnit, Guid> _productOrganizationUnitRepository;
    private readonly ILocalEventBus _localEventBus;

    public OrderAppService_EventPublishing_Tests()
    {
        _orderAppService = GetRequiredService<IOrderAppService>();
        _orderManager = GetRequiredService<OrderManager>();
        _organizationUnitRepository = GetRequiredService<IRepository<OrganizationUnit, Guid>>();
        _orderRepository = GetRequiredService<IRepository<OrderEntity, Guid>>();
        _productRepository = GetRequiredService<IRepository<Product, Guid>>();
        _productVariantRepository = GetRequiredService<IRepository<ProductVariant, Guid>>();
        _productOrganizationUnitRepository = GetRequiredService<IRepository<ProductOrganizationUnit, Guid>>();
        _localEventBus = GetRequiredService<ILocalEventBus>();
    }

    private async Task<OrganizationUnit> CreateBranchAsync(string code = "00001")
    {
        var branch = new OrganizationUnit(Guid.NewGuid(), "Test Branch");
        typeof(OrganizationUnit).GetProperty(nameof(OrganizationUnit.Code))!.SetValue(branch, code);
        return await _organizationUnitRepository.InsertAsync(branch, autoSave: true);
    }

    /// <summary>bkz. REST-203 - Product artık fiyatsız şemsiye kayıt; Order.AddLine artık bir ProductVariantId bekler.</summary>
    private async Task<Guid> CreateProductAsync(ProductStockMode stockMode = ProductStockMode.Recipe)
    {
        var product = new Product(
            Guid.NewGuid(),
            $"Product-{Guid.NewGuid():N}",
            $"PRD-{Guid.NewGuid():N}".Substring(0, 15),
            Guid.NewGuid());
        await _productRepository.InsertAsync(product, autoSave: true);

        var variant = new ProductVariant(
            Guid.NewGuid(),
            product.Id,
            name: null,
            code: $"VAR-{Guid.NewGuid():N}".Substring(0, 15),
            price: 25m,
            unit: "adet",
            currency: "TRY",
            isDefault: true);

        if (stockMode != ProductStockMode.Recipe)
        {
            variant.SetStockMode(stockMode, ingredientDefinitionId: null, quantity: null, unitCode: null);
        }
        await _productVariantRepository.InsertAsync(variant, autoSave: true);
        return variant.Id;
    }

    private async Task<OrderEntity> CreateOrderWithOneLineAsync(Guid branchId, Guid? productId = null)
    {
        var order = await _orderManager.CreateOrderAsync(branchId);
        var resolvedProductId = productId ?? await CreateProductAsync();
        order.AddLine(resolvedProductId, quantity: 1, unitPrice: 25m, taxRate: 0);
        await _orderRepository.InsertAsync(order, autoSave: true);
        return order;
    }

    [Fact]
    public async Task AddLineAsync_Should_Publish_OrderLineAddedEto_With_Persisted_Line_Id()
    {
        OrderLineAddedEto? captured = null;
        using var subscription = _localEventBus.Subscribe<OrderLineAddedEto>(e =>
        {
            captured = e;
            return Task.CompletedTask;
        });

        await WithUnitOfWorkAsync(async () =>
        {
            var branch = await CreateBranchAsync();
            var variantId = await CreateProductAsync();
            var branchProduct = new ProductOrganizationUnit(Guid.NewGuid(), variantId, branch.Id);
            branchProduct.Enable();
            await _productOrganizationUnitRepository.InsertAsync(
                branchProduct, autoSave: true);
            var order = await _orderManager.CreateOrderAsync(branch.Id);
            await _orderRepository.InsertAsync(order, autoSave: true);

            await _orderAppService.AddLineAsync(order.Id, new AddOrderLineDto
            {
                ProductVariantId = variantId,
                Quantity = 2m
            });

            captured.ShouldNotBeNull();
            captured!.OrderId.ShouldBe(order.Id);
            captured.OrganizationUnitId.ShouldBe(branch.Id);
            captured.ProductVariantId.ShouldBe(variantId);
            captured.OrderLineId.ShouldBeGreaterThan(0);
            captured.SelectedModifierOptionIds.ShouldBeEmpty();
        });
    }

    [Fact]
    public async Task FireLinesAsync_Should_Publish_OrderLineFiredEto()
    {
        OrderLineFiredEto? captured = null;
        using var subscription = _localEventBus.Subscribe<OrderLineFiredEto>(e =>
        {
            captured = e;
            return Task.CompletedTask;
        });

        await WithUnitOfWorkAsync(async () =>
        {
            var branch = await CreateBranchAsync();
            var order = await CreateOrderWithOneLineAsync(branch.Id);
            var lineId = order.Lines.Single().Id;

            await _orderAppService.FireLinesAsync(order.Id, new OrderLineIdsDto { LineIds = { lineId } });
        });

        captured.ShouldNotBeNull();
        captured!.Lines.Count.ShouldBe(1);
        captured.Lines[0].Quantity.ShouldBe(1m);
    }

    /// <summary>bkz. REST-200/201: mutfak gerektirmeyen (StockMode=None) satır doğrudan Teslim'e geçip stok tüketim event'ini yayınlar.</summary>
    [Fact]
    public async Task DeliverLinesDirectlyAsync_Should_Publish_OrderLineDeliveredEto_For_None_Mode_Product()
    {
        OrderLineDeliveredEto? captured = null;
        using var subscription = _localEventBus.Subscribe<OrderLineDeliveredEto>(e =>
        {
            captured = e;
            return Task.CompletedTask;
        });

        await WithUnitOfWorkAsync(async () =>
        {
            var branch = await CreateBranchAsync();
            var productId = await CreateProductAsync(ProductStockMode.None);
            var order = await CreateOrderWithOneLineAsync(branch.Id, productId);
            var lineId = order.Lines.Single().Id;

            var dto = await _orderAppService.DeliverLinesDirectlyAsync(order.Id, new OrderLineIdsDto { LineIds = { lineId } });

            dto.Lines.Single().Status.ShouldBe(OrderLineStatus.Delivered);
        });

        captured.ShouldNotBeNull();
        captured!.Lines.Count.ShouldBe(1);
    }

    /// <summary>bkz. REST-200/201: "kolayı mutfağa gönderemem" - StockMode=Recipe (kitchen prep gerektiren) ürünler doğrudan teslim edilemez.</summary>
    [Fact]
    public async Task DeliverLinesDirectlyAsync_Should_Throw_When_Product_Requires_Kitchen_Preparation()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var branch = await CreateBranchAsync();
            var productId = await CreateProductAsync(ProductStockMode.Recipe);
            var order = await CreateOrderWithOneLineAsync(branch.Id, productId);
            var lineId = order.Lines.Single().Id;

            var exception = await Record.ExceptionAsync(() =>
                _orderAppService.DeliverLinesDirectlyAsync(order.Id, new OrderLineIdsDto { LineIds = { lineId } }));

            exception.ShouldNotBeNull();
            exception.ShouldBeOfType<BusinessException>();
            ((BusinessException)exception).Code.ShouldBe(OrderErrorCodes.ProductRequiresKitchenPreparation);
        });
    }

    [Fact]
    public async Task CloseAsync_Should_Not_Publish_Any_Event()
    {
        object? captured = null;
        using var fired = _localEventBus.Subscribe<OrderLineFiredEto>(e => { captured = e; return Task.CompletedTask; });
        using var voided = _localEventBus.Subscribe<OrderLineVoidedEto>(e => { captured = e; return Task.CompletedTask; });
        using var cancelled = _localEventBus.Subscribe<OrderCancelledEto>(e => { captured = e; return Task.CompletedTask; });

        await WithUnitOfWorkAsync(async () =>
        {
            var branch = await CreateBranchAsync();
            var order = await CreateOrderWithOneLineAsync(branch.Id);
            var lineId = order.Lines.Single().Id;

            await _orderAppService.FireLinesAsync(order.Id, new OrderLineIdsDto { LineIds = { lineId } });
            captured = null; // Fire event'ini eledik, yalnızca Close sonrasını gözlemliyoruz.

            var line = order.Lines.Single();
            _orderManager.MarkLinesReady(order, new[] { line.Id });
            _orderManager.MarkLinesDelivered(order, new[] { line.Id });
            order.AddPayment(PaymentType.Cash, 25m, tip: 0, DateTime.Now);
            await _orderRepository.UpdateAsync(order, autoSave: true);

            var dto = await _orderAppService.CloseAsync(order.Id);
            dto.Status.ShouldBe((int)OrderStatus.Closed);
        });

        captured.ShouldBeNull();
    }

    [Fact]
    public async Task CancelAsync_Should_Publish_OrderCancelledEto_And_OrderLineVoidedEto_For_Fired_Lines()
    {
        OrderCancelledEto? capturedCancelled = null;
        OrderLineVoidedEto? capturedVoided = null;
        using var cancelledSub = _localEventBus.Subscribe<OrderCancelledEto>(e =>
        {
            capturedCancelled = e;
            return Task.CompletedTask;
        });
        using var voidedSub = _localEventBus.Subscribe<OrderLineVoidedEto>(e =>
        {
            capturedVoided = e;
            return Task.CompletedTask;
        });

        var orderId = await WithUnitOfWorkAsync(async () =>
        {
            var branch = await CreateBranchAsync();
            var order = await CreateOrderWithOneLineAsync(branch.Id);
            var lineId = order.Lines.Single().Id;
            await _orderAppService.FireLinesAsync(order.Id, new OrderLineIdsDto { LineIds = { lineId } });

            var dto = await _orderAppService.CancelAsync(
                order.Id,
                new CancelOrderDto { WasteReason = WasteReason.Dropped, WasteReasonNote = "test" });
            dto.Status.ShouldBe((int)OrderStatus.Cancelled);

            return order.Id;
        });

        capturedCancelled.ShouldNotBeNull();
        capturedCancelled!.OrderId.ShouldBe(orderId);

        capturedVoided.ShouldNotBeNull();
        capturedVoided!.Type.ShouldBe(OrderLineStatus.Waste);
        capturedVoided.WasteReason.ShouldBe(WasteReason.Dropped);
    }

    [Fact]
    public async Task CancelAsync_Should_Not_Publish_OrderLineVoidedEto_When_No_Line_Was_Fired()
    {
        OrderLineVoidedEto? captured = null;
        using var subscription = _localEventBus.Subscribe<OrderLineVoidedEto>(e =>
        {
            captured = e;
            return Task.CompletedTask;
        });

        await WithUnitOfWorkAsync(async () =>
        {
            var branch = await CreateBranchAsync();
            var order = await CreateOrderWithOneLineAsync(branch.Id); // satır hiç mutfağa gönderilmedi

            var dto = await _orderAppService.CancelAsync(
                order.Id, new CancelOrderDto { WasteReason = null, WasteReasonNote = null });

            dto.Status.ShouldBe((int)OrderStatus.Cancelled);
        });

        captured.ShouldBeNull();
    }

    /// <summary>
    /// onUnitOfWorkComplete:false ile event, ambient UOW commit olmadan (hatta hiç edilmese bile)
    /// SENKRON dispatch edilir - REST-103'ün asıl kanıtladığı davranış budur. Eski (default:true)
    /// davranışta event, uow.CompleteAsync() çağrılana kadar kuyrukta beklerdi.
    /// </summary>
    [Fact]
    public async Task Event_Should_Be_Published_Synchronously_Before_UnitOfWork_Completes()
    {
        OrderLineFiredEto? captured = null;
        using var subscription = _localEventBus.Subscribe<OrderLineFiredEto>(e =>
        {
            captured = e;
            return Task.CompletedTask;
        });

        using (var scope = ServiceProvider.CreateScope())
        {
            var uowManager = scope.ServiceProvider.GetRequiredService<IUnitOfWorkManager>();

            using (uowManager.Begin(new AbpUnitOfWorkOptions()))
            {
                var branch = await CreateBranchAsync();
                var order = await CreateOrderWithOneLineAsync(branch.Id);
                var lineId = order.Lines.Single().Id;

                var orderAppService = scope.ServiceProvider.GetRequiredService<IOrderAppService>();
                await orderAppService.FireLinesAsync(order.Id, new OrderLineIdsDto { LineIds = { lineId } });

                // uow.CompleteAsync() bilerek ÇAĞRILMADI - yine de event zaten yayınlanmış olmalı.
                captured.ShouldNotBeNull();
            }
        }
    }

    /// <summary>
    /// REST-103/131'in çekirdek iddiası: "Handler hata fırlatırsa satır geçişi de geri alınır."
    /// Bunun GEREK koşulu, handler'ın fırlattığı istisnanın FireLinesAsync'e kadar SIZMASIDIR -
    /// sızmazsa ambient UOW sorunsuz commit olur ve geri alma hiç tetiklenmez. Bu test tam olarak
    /// bunu, GERÇEK OrderLineFiredEventHandler'ı (mock değil - OrderTestsModule artık Inventory.
    /// Application/EntityFrameworkCore + Recipe.EntityFrameworkCore'a da bağımlı) yetersiz stokla
    /// tetikleyerek kanıtlıyor.
    ///
    /// ⚠️ KAPSAM SINIRI: Bu test yalnızca istisnanın yukarı sızdığını doğrular - satırın DB'de
    /// gerçekten "Yeni" durumuna geri döndüğünü DOĞRULAMAZ. Bu modül (Order.Tests) - tıpkı
    /// Inventory/Recipe/Shared.Tests gibi - aynı SQLite bağlantısını paylaşan birden fazla
    /// DbContext (Order/Inventory/Recipe/Shared/Product) içerdiğinden, SqliteConnection iç içe
    /// transaction desteklemediği için TransactionBehavior=Disabled ile çalışıyor (bkz.
    /// ConfigureDatabaseTransactions - AddAlwaysDisableUnitOfWorkTransaction manuel açılan UOW'lar
    /// için de bunu zorluyor). Bu yüzden DB-seviyesi geri alma burada TEKNİK OLARAK test
    /// edilemiyor. Production'da (Restaurant.Web) Order ve Inventory TEK bir WebDbContext ve
    /// dolayısıyla TEK bir gerçek DB transaction'ı paylaştığından bu kısıt geçerli değildir; ancak
    /// bunu otomatik testle kanıtlamak, gerçek bir ilişkisel DB test container'ı veya tüm
    /// modülleri WebDbContext gibi birleştiren ayrı bir entegrasyon test host'u gerektirir - bu
    /// oturumun kapsamı dışında bırakıldı.
    /// </summary>
    [Fact]
    public async Task FireLinesAsync_Should_Propagate_Exception_When_Inventory_Handler_Fails()
    {
        var recipeRepository = GetRequiredService<IRepository<Recipe, Guid>>();
        var definitionRepository = GetRequiredService<IRepository<IngredientDefinition, Guid>>();
        var ingredientRepository = GetRequiredService<IRepository<Ingredient, Guid>>();

        await WithUnitOfWorkAsync(async () =>
        {
            var branch = await CreateBranchAsync();
            var productId = await CreateProductAsync();

            var baseUnit = new UnitOfMeasure("kg", "Kilogram", UnitType.Weight);
            var definition = new IngredientDefinition(
                Guid.NewGuid(),
                $"Ingredient-{Guid.NewGuid():N}",
                $"ING-{Guid.NewGuid():N}".Substring(0, 15),
                baseUnit);
            await definitionRepository.InsertAsync(definition, autoSave: true);

            var ingredient = new Ingredient(Guid.NewGuid(), definition.Id, unitCost: 10m)
            {
                OrganizationUnitId = branch.Id
            };
            ingredient.AdjustStock(1, "test - yetersiz stok senaryosu"); // çok az stok
            await ingredientRepository.InsertAsync(ingredient, autoSave: true);

            var recipe = new Recipe(Guid.NewGuid(), productId, portionSize: 1);
            recipe.AddItem(definition.Id, quantity: 5m, unitCode: "kg"); // mevcut stoktan fazla
            await recipeRepository.InsertAsync(recipe, autoSave: true);

            var order = await CreateOrderWithOneLineAsync(branch.Id, productId);
            var lineId = order.Lines.Single().Id;

            var exception = await Record.ExceptionAsync(() =>
                _orderAppService.FireLinesAsync(order.Id, new OrderLineIdsDto { LineIds = { lineId } }));

            exception.ShouldNotBeNull();
            exception.ShouldBeOfType<BusinessException>();
        });
    }
}
