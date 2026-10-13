using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Claims;
using System.Text.Json;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Restaurant.Inventory.Entities;
using Restaurant.Inventory;
using Restaurant.Order;
using Restaurant.Order.Entities;
using Restaurant.Shared.Data;
using Restaurant.Shared.Entities;
using Restaurant.Shared.Enums;
using Restaurant.Shared.Organizations;
using Restaurant.Shared.Sync;
using Restaurant.Sync.Bootstrap;
using Restaurant.Sync.Entities;
using Restaurant.Sync.Events;
using Shouldly;
using Volo.Abp;
using Volo.Abp.Data;
using Volo.Abp.DependencyInjection;
using Volo.Abp.Domain.Repositories;
using Volo.Abp.MultiTenancy;
using Volo.Abp.Security.Claims;
using Volo.Abp.Uow;
using Xunit;
using OrderEntity = Restaurant.Order.Entities.Order;

namespace Restaurant.Sync.Tests.Events.Equality;

/// <summary>
/// Uçtan uca eşitlik: kutuda bir senaryo çalışır, yakalanan olaylar ayrı bir bulut veritabanında
/// projektörle uygulanır ve iki taraftaki aggregate EF modeli üzerinden alan alan karşılaştırılır.
/// Bu test sonraki her fazın bitti ölçütüdür; yeni bir alan kendiliğinden karşılaştırmaya girer.
/// </summary>
public class SyncEventEquality_Tests : SyncIntegrationTestBase
{
    private static readonly Guid BranchId = SyncTestData.BranchId;
    private readonly Guid _tenantId = Guid.NewGuid();
    private readonly Guid _userId = Guid.NewGuid();

    /* AC-57: sipariş ve ödeme */

    [Fact]
    public async Task Order_and_payment_should_be_equal_on_box_and_cloud()
    {
        // ABP, entity'nin kiracısını kurucuda o anki kiracıdan alır; kutuda nesneler bu bağlamda oluşur.
        using var tenant = GetRequiredService<ICurrentTenant>().Change(_tenantId);
        var order = new OrderEntity(Guid.NewGuid(), BranchId, $"ESIT-{Guid.NewGuid():N}"[..20]);
        order.AcquireOwnership(BranchId, DateTime.UtcNow, 0);
        order.AddLine(Guid.NewGuid(), quantity: 2, unitPrice: 12.5m, taxRate: 10m, unitCost: 4m);
        var removed = order.AddLine(Guid.NewGuid(), quantity: 1, unitPrice: 3m, taxRate: 0);
        await OnBoxAsync<OrderEntity>(r => r.InsertAsync(order, autoSave: true));

        Guid paymentId = default;
        await OnBoxAsync<OrderEntity>(async r =>
        {
            var stored = await r.GetAsync(order.Id);
            stored.UpdateLineQuantity(stored.Lines.First(x => x.LineKey != removed.LineKey), 3m);
            stored.RemoveLine(stored.Lines.Single(x => x.LineKey == removed.LineKey));
            stored.AddLine(Guid.NewGuid(), quantity: 1, unitPrice: 7.25m, taxRate: 1m);
            stored.FireLines(stored.Lines.ToList(), DateTime.UtcNow);
            paymentId = stored.AddPayment(PaymentType.Cash, 10m, 1m, DateTime.UtcNow, _userId).Id;
        });

        using var cloud = new CloudDatabase(GetRequiredService<IAbpLazyServiceProvider>());
        await ProjectStreamAsync(cloud, SyncEventTypes.Order, order.Id);
        await ProjectStreamAsync(cloud, SyncEventTypes.Payment, paymentId);

        (await DifferencesAsync(cloud, typeof(OrderEntity), order.Id)).ShouldBeEmpty();
        (await DifferencesAsync(cloud, typeof(Payment), paymentId)).ShouldBeEmpty();
    }

    /* AC-57: kasa oturumu ve kasa hareketi */

    [Fact]
    public async Task Cash_session_and_cash_movement_should_be_equal_on_box_and_cloud()
    {
        // ABP, entity'nin kiracısını kurucuda o anki kiracıdan alır; kutuda nesneler bu bağlamda oluşur.
        using var tenant = GetRequiredService<ICurrentTenant>().Change(_tenantId);
        var session = new CashSession(Guid.NewGuid(), BranchId, _userId, 150m, DateTime.UtcNow, _userId);
        session.AcquireOwnership(BranchId, DateTime.UtcNow, 0);
        await OnBoxAsync<CashSession>(r => r.InsertAsync(session, autoSave: true));
        var movement = new CashMovement(Guid.NewGuid(), BranchId, session.Id, CashMovementType.CashTopUp, 25m, "Bozuk para");
        await OnBoxAsync<CashMovement>(r => r.InsertAsync(movement, autoSave: true));
        // Kapanış fotoğrafıyla kapatılır: fotoğrafın alanları da karşılaştırmaya boş olmayan değerlerle girer.
        await OnBoxAsync<CashSession>(async r => (await r.GetAsync(session.Id)).Close(180m,
            new CashSessionClosingCalculation(40m, 60m, 5m, 2m, 3m, 25m, 10m, true), DateTime.UtcNow, _userId));

        using var cloud = new CloudDatabase(GetRequiredService<IAbpLazyServiceProvider>());
        await ProjectStreamAsync(cloud, SyncEventTypes.CashSession, session.Id);
        await ProjectStreamAsync(cloud, SyncEventTypes.CashMovement, movement.Id);

        (await DifferencesAsync(cloud, typeof(CashSession), session.Id)).ShouldBeEmpty();
        (await DifferencesAsync(cloud, typeof(CashMovement), movement.Id)).ShouldBeEmpty();
    }

    /* AC-57: iş günü */

    [Fact]
    public async Task Business_day_should_be_equal_on_box_and_cloud()
    {
        // ABP, entity'nin kiracısını kurucuda o anki kiracıdan alır; kutuda nesneler bu bağlamda oluşur.
        using var tenant = GetRequiredService<ICurrentTenant>().Change(_tenantId);
        var day = new BusinessDay(Guid.NewGuid(), BranchId, new DateOnly(2026, 10, 9), DateTime.UtcNow, _userId);
        day.AcquireOwnership(BranchId, DateTime.UtcNow, 0);
        await OnBoxAsync<BusinessDay>(r => r.InsertAsync(day, autoSave: true));
        await OnBoxAsync<BusinessDay>(async r => (await r.GetAsync(day.Id)).Close(DateTime.UtcNow, _userId));

        using var cloud = new CloudDatabase(GetRequiredService<IAbpLazyServiceProvider>());
        await ProjectStreamAsync(cloud, SyncEventTypes.BusinessDay, day.Id);

        (await DifferencesAsync(cloud, typeof(BusinessDay), day.Id)).ShouldBeEmpty();
    }

    /* AC-57: stok hareketi */

    [Fact]
    public async Task Stock_transaction_should_be_equal_on_box_and_cloud()
    {
        // ABP, entity'nin kiracısını kurucuda o anki kiracıdan alır; kutuda nesneler bu bağlamda oluşur.
        using var tenant = GetRequiredService<ICurrentTenant>().Change(_tenantId);
        var definition = new IngredientDefinition(Guid.NewGuid(), "Eşitlik unu", $"ESIT-{Guid.NewGuid():N}"[..16], UnitOfMeasure.Kilogram);
        var ingredient = new Ingredient(Guid.NewGuid(), definition.Id, unitCost: 3.2m) { OrganizationUnitId = BranchId };
        await OnBoxAsync<IngredientDefinition>(r => r.InsertAsync(definition, autoSave: true));
        await OnBoxAsync<Ingredient>(r => r.InsertAsync(ingredient, autoSave: true));
        var transaction = new StockTransaction(Guid.NewGuid(), ingredient.Id, -2.5m, StockTransactionType.Sale, 3.2m, BranchId,
            referenceNumber: "SIP-1", notes: "satış");
        await OnBoxAsync<StockTransaction>(r => r.InsertAsync(transaction, autoSave: true));

        using var cloud = new CloudDatabase(GetRequiredService<IAbpLazyServiceProvider>());
        await ProjectStreamAsync(cloud, SyncEventTypes.StockTransaction, transaction.Id);

        (await DifferencesAsync(cloud, typeof(StockTransaction), transaction.Id)).ShouldBeEmpty();
    }

    /* Spec 0011 AC-31, AC-32: kutudaki gerçek satış; indirimli, iki ödemeli, bir satırı iptal edilmiş, kapanmış. */

    [Fact]
    public async Task Should_Be_Equal_On_Box_And_Cloud_When_Discounted_Split_Paid_Order_With_Wasted_Line_Is_Closed()
    {
        var shop = await BoxShop.ArrangeAsync(ServiceProvider, tenantId: _tenantId);
        var orders = shop.Get<Restaurant.Order.Services.IOrderAppService>();
        var order = await shop.OpenWithLineAsync();
        await shop.RunAsync(async () => order = await orders.AddLineAsync(order.Id,
            new Restaurant.Order.Dtos.AddOrderLineDto { ProductVariantId = shop.VariantId, Quantity = 1m }));
        var kept = order.Lines.OrderBy(x => x.Id).First().Id;
        var wasted = order.Lines.OrderBy(x => x.Id).Last().Id;
        await shop.RunAsync(async () => order = await orders.FireLinesAsync(order.Id,
            new Restaurant.Order.Dtos.OrderLineIdsDto { LineIds = { kept, wasted } }));
        await shop.RunAsync(async () => order = await orders.WasteLineAsync(order.Id, wasted,
            new Restaurant.Order.Dtos.WasteOrderLineDto { Reason = WasteReason.CookingError }));
        await shop.RunAsync(async () => order = await orders.MarkLinesReadyAsync(order.Id, new Restaurant.Order.Dtos.OrderLineIdsDto { LineIds = { kept } }));
        await shop.RunAsync(async () => order = await orders.MarkLinesDeliveredAsync(order.Id, new Restaurant.Order.Dtos.OrderLineIdsDto { LineIds = { kept } }));
        await shop.RunAsync(async () => order = await orders.ApplyDiscountAsync(order.Id, new Restaurant.Order.Dtos.ApplyDiscountDto { Amount = 2m }));
        await shop.RunAsync(async () => order = await orders.AddPaymentAsync(order.Id,
            new Restaurant.Order.Dtos.AddPaymentDto { PaymentType = PaymentType.Card, Amount = 10m }));
        await shop.RunAsync(async () => order = await orders.AddPaymentAsync(order.Id,
            new Restaurant.Order.Dtos.AddPaymentDto { PaymentType = PaymentType.MealCard, Amount = order.TotalAmount - 10m }));
        await shop.RunAsync(async () => order = await orders.CloseAsync(order.Id));
        order.Status.ShouldBe((int)OrderStatus.Closed);

        var paymentIds = order.Payments.Select(x => x.Id).ToList();
        var transactionIds = await shop.ReadAsync(async () =>
            (await shop.Get<IRepository<StockTransaction, Guid>>().GetListAsync(x => x.IngredientId == shop.CardId))
                .Select(x => x.Id).ToList());
        paymentIds.Count.ShouldBe(2);
        transactionIds.Count.ShouldBe(4); // iki satış, iptalin geri alınması ve firesi

        using var cloud = new CloudDatabase(GetRequiredService<IAbpLazyServiceProvider>());
        await ProjectStreamAsync(cloud, SyncEventTypes.Order, order.Id, branchId: shop.BranchId);
        foreach (var id in paymentIds)
        {
            await ProjectStreamAsync(cloud, SyncEventTypes.Payment, id, branchId: shop.BranchId);
        }

        foreach (var id in transactionIds)
        {
            await ProjectStreamAsync(cloud, SyncEventTypes.StockTransaction, id, branchId: shop.BranchId);
        }

        (await DifferencesAsync(cloud, typeof(OrderEntity), order.Id)).ShouldBeEmpty();
        foreach (var id in paymentIds)
        {
            (await DifferencesAsync(cloud, typeof(Payment), id)).ShouldBeEmpty();
        }

        foreach (var id in transactionIds)
        {
            (await DifferencesAsync(cloud, typeof(StockTransaction), id)).ShouldBeEmpty();
        }

        // Spec 0011 AC-23: buluttaki hareketin satır anahtarı buluttaki siparişin aynı satırını gösterir.
        using (GetRequiredService<ICurrentTenant>().Change(_tenantId))
        using (GetRequiredService<IDataFilter>().Disable<IMultiOrganizationUnit>())
        {
            var cloudOrder = await cloud.For(typeof(OrderEntity)).Set<OrderEntity>().Include(x => x.Lines).SingleAsync(x => x.Id == order.Id);
            var cloudTransactions = await cloud.For(typeof(StockTransaction)).Set<StockTransaction>()
                .Where(x => transactionIds.Contains(x.Id)).ToListAsync();
            var wastedKey = cloudOrder.Lines.Single(x => x.Status == OrderLineStatus.Waste).LineKey;
            var keptKey = cloudOrder.Lines.Single(x => x.Status == OrderLineStatus.Delivered).LineKey;
            cloudTransactions.Count(x => x.OrderLineKey == wastedKey).ShouldBe(3);
            cloudTransactions.Count(x => x.OrderLineKey == keptKey).ShouldBe(1);
        }
    }

    /* Envanter belgeleri: kutuda gerçek servislerle */

    [Fact]
    public async Task Should_Be_Equal_In_Cloud_When_Stock_Count_Is_Created_Started_Counted_And_Approved_On_Box()
    {
        var shop = await BoxShop.ArrangeAsync(ServiceProvider, tenantId: _tenantId);
        var counts = shop.Get<Restaurant.Inventory.Services.IStockCountAppService>();
        Restaurant.Inventory.Dtos.StockCountDtos.StockCountDto count = null!;
        await shop.RunAsync(async () => count = await counts.CreateAsync(new Restaurant.Inventory.Dtos.StockCountDtos.CreateStockCountDto
        {
            IsFullCount = false,
            IngredientIds = new List<Guid> { shop.CardId }
        }));
        await shop.RunAsync(() => counts.StartAsync(count.Id));
        await shop.RunAsync(() => counts.SetLineActualQuantityAsync(count.Id, shop.CardId,
            new Restaurant.Inventory.Dtos.StockCountDtos.SetStockCountLineActualQuantityDto { Quantity = 8m, UnitCode = "kg" }));
        await shop.RunAsync(() => counts.ApproveAsync(count.Id));

        using var cloud = new CloudDatabase(GetRequiredService<IAbpLazyServiceProvider>());
        await ProjectStreamAsync(cloud, SyncEventTypes.StockCount, count.Id, branchId: shop.BranchId);

        (await DifferencesAsync(cloud, typeof(StockCount), count.Id)).ShouldBeEmpty();
    }

    [Fact]
    public async Task Should_Be_Equal_In_Cloud_When_Transfer_Is_Created_And_Sent_On_Box()
    {
        var shop = await BoxShop.ArrangeAsync(ServiceProvider, tenantId: _tenantId);
        var destination = Guid.NewGuid();
        await shop.UowAsync(() => shop.Get<Volo.Abp.Identity.OrganizationUnitManager>().CreateAsync(
            new Volo.Abp.Identity.OrganizationUnit(destination, $"Hedef {destination:N}", tenantId: _tenantId)));
        var transfers = shop.Get<Restaurant.Inventory.Services.IStockTransferAppService>();
        Restaurant.Inventory.Dtos.StockTransferDtos.StockTransferDto transfer = null!;
        await shop.RunAsync(async () => transfer = await transfers.CreateAsync(new Restaurant.Inventory.Dtos.StockTransferDtos.CreateStockTransferDto
        {
            DestinationOrganizationUnitId = destination,
            Lines = { new Restaurant.Inventory.Dtos.StockTransferDtos.CreateStockTransferLineDto
            {
                IngredientDefinitionId = shop.DefinitionId, SentQuantity = 3m, UnitCode = "kg"
            } }
        }));
        await shop.RunAsync(() => transfers.SendAsync(transfer.Id));

        using var cloud = new CloudDatabase(GetRequiredService<IAbpLazyServiceProvider>());
        await ProjectStreamAsync(cloud, SyncEventTypes.StockTransfer, transfer.Id, branchId: shop.BranchId);

        (await DifferencesAsync(cloud, typeof(StockTransfer), transfer.Id)).ShouldBeEmpty();
    }

    [Fact]
    public async Task Should_Be_Equal_In_Cloud_When_Production_Order_Is_Written_On_Box()
    {
        var shop = await BoxShop.ArrangeAsync(ServiceProvider, tenantId: _tenantId);
        ProductionOrder production = null!;
        await shop.RunAsync(async () =>
        {
            production = new ProductionOrder(Guid.NewGuid(), shop.BranchId, Guid.NewGuid(), shop.DefinitionId,
                $"PR-{Guid.NewGuid():N}"[..12], DateTime.UtcNow, 4m, 3.5m, "kg", "TRY", "kutu üretimi");
            production.AddLine(shop.DefinitionId, "kg", 2m, 10m, 2.2m, 3.33m, 7.33m);
            production.AddLine(shop.DefinitionId, "g", 500m, 0m, 500m, 0.01m, 5m);
            await shop.Get<IRepository<ProductionOrder, Guid>>().InsertAsync(production, autoSave: true);
        });

        using var cloud = new CloudDatabase(GetRequiredService<IAbpLazyServiceProvider>());
        await ProjectStreamAsync(cloud, SyncEventTypes.ProductionOrder, production.Id, branchId: shop.BranchId);

        (await DifferencesAsync(cloud, typeof(ProductionOrder), production.Id)).ShouldBeEmpty();
    }

    [Fact]
    public async Task Should_Be_Equal_In_Cloud_When_Receipt_Order_And_Return_Are_Written_On_Box()
    {
        var shop = await BoxShop.ArrangeAsync(ServiceProvider, tenantId: _tenantId);
        var order = await ArrangeSentOrderAsync(shop);
        using var cloud = new CloudDatabase(GetRequiredService<IAbpLazyServiceProvider>());
        await CopyToCloudAsync(cloud, order);

        Restaurant.Inventory.Dtos.GoodsReceiptDtos.GoodsReceiptDto receipt = null!;
        await shop.RunAsync(async () => receipt = await shop.Get<Restaurant.Inventory.Services.IGoodsReceiptAppService>().CreateAsync(
            new Restaurant.Inventory.Dtos.GoodsReceiptDtos.CreateGoodsReceiptDto
            {
                PurchaseOrderId = order.Id,
                ReceiptDate = DateTime.Now.Date,
                DocumentNumber = $"IRS-{Guid.NewGuid():N}"[..12],
                Lines = { new Restaurant.Inventory.Dtos.GoodsReceiptDtos.CreateGoodsReceiptLineDto
                {
                    PurchaseOrderLineId = order.Lines.Single().Id, Quantity = 4m, UnitPrice = 21m, TaxRate = 1m,
                    BatchNumber = "LOT-ESIT", ExpirationDate = DateTime.Today.AddDays(10)
                } }
            }));
        Restaurant.Inventory.Dtos.SupplierReturnDtos.SupplierReturnDto supplierReturn = null!;
        await shop.RunAsync(async () => supplierReturn = await shop.Get<Restaurant.Inventory.Services.ISupplierReturnAppService>().CreateAsync(
            new Restaurant.Inventory.Dtos.SupplierReturnDtos.CreateSupplierReturnDto
            {
                GoodsReceiptId = receipt.Id,
                ReturnDate = DateTime.Now.Date,
                DocumentNumber = $"IAD-{Guid.NewGuid():N}"[..12],
                Lines = { new Restaurant.Inventory.Dtos.SupplierReturnDtos.CreateSupplierReturnLineDto
                {
                    GoodsReceiptLineId = receipt.Lines.Single().Id, Quantity = 1m,
                    ReasonType = SupplierReturnReasonType.Damaged
                } }
            }));

        await ProjectStreamAsync(cloud, SyncEventTypes.PurchaseOrder, order.Id, branchId: shop.BranchId);
        await ProjectStreamAsync(cloud, SyncEventTypes.GoodsReceipt, receipt.Id, branchId: shop.BranchId);
        await ProjectStreamAsync(cloud, SyncEventTypes.SupplierReturn, supplierReturn.Id, branchId: shop.BranchId);

        (await DifferencesAsync(cloud, typeof(PurchaseOrder), order.Id)).ShouldBeEmpty();
        (await DifferencesAsync(cloud, typeof(GoodsReceipt), receipt.Id)).ShouldBeEmpty();
        (await DifferencesAsync(cloud, typeof(SupplierReturn), supplierReturn.Id)).ShouldBeEmpty();
    }

    /* AC-58: yansıtılmayan bir alan adıyla raporlanır. */

    [Fact]
    public async Task A_field_that_was_not_projected_should_be_reported_with_aggregate_and_field_name()
    {
        // ABP, entity'nin kiracısını kurucuda o anki kiracıdan alır; kutuda nesneler bu bağlamda oluşur.
        using var tenant = GetRequiredService<ICurrentTenant>().Change(_tenantId);
        var order = new OrderEntity(Guid.NewGuid(), BranchId, $"ESIT-{Guid.NewGuid():N}"[..20]);
        order.StampCatalogVersion(new DateTime(2026, 10, 9, 8, 0, 0, DateTimeKind.Utc));
        order.AddLine(Guid.NewGuid(), quantity: 1, unitPrice: 5m, taxRate: 0);
        await OnBoxAsync<OrderEntity>(r => r.InsertAsync(order, autoSave: true));

        // Projektörün bir alanı yazmadığı durum: alan gövdeden düşer, bulut boş bırakır.
        using var cloud = new CloudDatabase(GetRequiredService<IAbpLazyServiceProvider>());
        await ProjectStreamAsync(cloud, SyncEventTypes.Order, order.Id, body => body.Values.Remove("CatalogVersion"));

        (await DifferencesAsync(cloud, typeof(OrderEntity), order.Id)).ShouldContain(x => x.StartsWith("Order.CatalogVersion:"));
    }

    /* AC-59: owned çocuktaki fark alan adıyla raporlanır. */

    [Fact]
    public async Task A_difference_in_an_owned_child_should_be_reported_with_its_path()
    {
        // ABP, entity'nin kiracısını kurucuda o anki kiracıdan alır; kutuda nesneler bu bağlamda oluşur.
        using var tenant = GetRequiredService<ICurrentTenant>().Change(_tenantId);
        var order = new OrderEntity(Guid.NewGuid(), BranchId, $"ESIT-{Guid.NewGuid():N}"[..20]);
        var line = order.AddLine(Guid.NewGuid(), quantity: 1, unitPrice: 5m, taxRate: 0);
        await OnBoxAsync<OrderEntity>(r => r.InsertAsync(order, autoSave: true));

        using var cloud = new CloudDatabase(GetRequiredService<IAbpLazyServiceProvider>());
        await ProjectStreamAsync(cloud, SyncEventTypes.Order, order.Id,
            body => body.Owned["Lines"].Single().Values["Quantity"] = JsonSerializer.SerializeToElement(9m));

        var differences = await DifferencesAsync(cloud, typeof(OrderEntity), order.Id);
        differences.ShouldContain(x => x.StartsWith("Order/Lines[LineKey=") && x.Contains($"{line.LineKey}") && x.Contains("].Quantity:"));
    }

    /* AC-60: karşılaştırma dışı alanlar tek yerde, gerekçeli. */

    [Fact]
    public async Task Excluded_fields_should_be_the_concurrency_stamp_local_line_ids_and_ownership()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var model = (await BootstrapDbContextResolver.GetDbContextAsync(ServiceProvider, typeof(OrderEntity))).Model;
            var order = model.FindEntityType(typeof(OrderEntity))!;
            var line = model.FindEntityType(typeof(OrderLine))!;

            order.GetProperties().Where(p => AggregateComparer.IsExcluded(order, p)).Select(p => p.Name).OrderBy(x => x)
                .ShouldBe(new[] { "ConcurrencyStamp", "OwnerOrganizationUnitId", "OwnershipAcquiredAt", "OwnershipVersion" });
            line.GetProperties().Where(p => AggregateComparer.IsExcluded(line, p)).Select(p => p.Name)
                .ShouldBe(new[] { "Id" });
        });
    }

    /* ========================================
     * YARDIMCILAR
     * ======================================== */

    /// <summary>Bulutun hazırlayıp gönderdiği, tanım kanalıyla kutuya inmiş tek satırlı satınalma siparişi.</summary>
    private static async Task<PurchaseOrder> ArrangeSentOrderAsync(BoxShop shop)
    {
        var suffix = Guid.NewGuid().ToString("N")[..8];
        PurchaseOrder order = null!;
        await shop.UowAsync(async () =>
        {
            using var import = BootstrapImportScope.Begin();
            var supplier = new Supplier(Guid.NewGuid(), $"Tedarikçi {suffix}", "1234567890", $"SUP-{suffix}");
            await shop.Get<IRepository<Supplier, Guid>>().InsertAsync(supplier, autoSave: true);
            order = new PurchaseOrder(Guid.NewGuid(), shop.BranchId, supplier.Id, $"PO-{suffix}", DateTime.Now, "TRY");
            order.AddLine(shop.DefinitionId, 10m, "kg", 20m, 1m);
            order.SubmitForApproval();
            order.Approve(shop.UserId, DateTime.Now);
            order.MarkAsSent();
            await shop.Get<IRepository<PurchaseOrder, Guid>>().InsertAsync(order, autoSave: true);
        });

        return await shop.ReadAsync(() => shop.Get<IRepository<PurchaseOrder, Guid>>().GetAsync(order.Id, includeDetails: true));
    }

    /// <summary>Siparişi kutudaki kimlikleriyle bulut veritabanına yazar: sipariş bulutta doğar.</summary>
    private async Task CopyToCloudAsync(CloudDatabase cloud, PurchaseOrder order)
    {
        using (GetRequiredService<ICurrentTenant>().Change(_tenantId))
        using (GetRequiredService<IDataFilter>().Disable<IMultiOrganizationUnit>())
        {
            BootstrapRow row = null!;
            await WithUnitOfWorkAsync(async () =>
            {
                var boxContext = await BootstrapDbContextResolver.GetDbContextAsync(ServiceProvider, typeof(PurchaseOrder));
                row = BootstrapRowSerializer.ToRow(boxContext.Entry((await boxContext.FindAsync<PurchaseOrder>(order.Id))!));
            });

            var cloudContext = cloud.For(typeof(PurchaseOrder));
            BootstrapRowSerializer.Insert(cloudContext, cloudContext.Model.FindEntityType(typeof(PurchaseOrder))!, row);
            await cloudContext.SaveChangesAsync();
            cloudContext.ChangeTracker.Clear();
        }
    }

    /// <summary>Kutudaki gibi: kiracı, şube, kullanıcı ve terminal bağlamı; olay yakalama açık.</summary>
    private async Task OnBoxAsync<TEntity>(Func<IRepository<TEntity, Guid>, Task> action)
        where TEntity : class, Volo.Abp.Domain.Entities.IEntity<Guid>
    {
        var current = GetRequiredService<ICurrentOrganizationUnit>();
        var previous = current.Id;
        current.Change(BranchId);
        try
        {
            using var tenant = GetRequiredService<ICurrentTenant>().Change(_tenantId);
            using var actor = GetRequiredService<ICurrentPrincipalAccessor>().Change(new ClaimsPrincipal(
                new ClaimsIdentity(new[] { new Claim(AbpClaimTypes.UserId, _userId.ToString()) }, "box-pin")));
            using var terminal = GetRequiredService<ICurrentTerminal>().Change(Guid.NewGuid(), null);
            using var uow = GetRequiredService<IUnitOfWorkManager>().Begin(requiresNew: true, isTransactional: true);
            await action(GetRequiredService<IRepository<TEntity, Guid>>());
            await uow.CompleteAsync();
        }
        finally
        {
            current.Change(previous);
        }
    }

    /// <summary>Akışın olaylarını sırayla okur ve bulut veritabanına yansıtır.</summary>
    private async Task ProjectStreamAsync(CloudDatabase cloud, string eventType, Guid aggregateId, Action<BootstrapRow>? tamper = null,
        Guid? branchId = null)
    {
        var streamId = $"{eventType}/{aggregateId}";
        List<SyncEventOutbox> events = null!;
        using (GetRequiredService<ICurrentTenant>().Change(_tenantId))
        using (GetRequiredService<IDataFilter>().Disable<IMultiOrganizationUnit>())
        {
            await WithUnitOfWorkAsync(async () =>
                events = (await GetRequiredService<IRepository<SyncEventOutbox, Guid>>().GetQueryableAsync())
                    .Where(x => x.StreamId == streamId).OrderBy(x => x.StreamSeq).ToList());
        }

        events.ShouldNotBeEmpty(streamId);
        await ProjectAsync(cloud, eventType, streamId, events, tamper, branchId ?? BranchId);
    }

    private async Task ProjectAsync(CloudDatabase cloud, string eventType, string streamId, List<SyncEventOutbox> events,
        Action<BootstrapRow>? tamper, Guid branchId)
    {
        var reader = GetRequiredService<SyncEventReader>();
        var upstream = reader.Registrations.Select(x => x.ClrType).ToHashSet();
        var registration = reader.FindRegistration(eventType)!;
        var dbContext = cloud.For(registration.ClrType);
        var entityType = dbContext.Model.FindEntityType(registration.ClrType)!;

        foreach (var outbox in events)
        {
            var decision = reader.Read(outbox.ToEvent(Guid.NewGuid()), dbContext.Model);
            decision.Outcome.ShouldBe(SyncEventReadOutcome.Applicable, $"{streamId}#{outbox.StreamSeq}");
            var body = decision.Body!;
            tamper?.Invoke(body);

            using (GetRequiredService<ICurrentTenant>().Change(_tenantId))
            using (GetRequiredService<IDataFilter>().Disable<IMultiOrganizationUnit>())
            using (GetRequiredService<IDataFilter>().Disable<ISoftDelete>())
            using (SyncProjectionScope.Begin())
            {
                var outcome = SyncEventProjector.Project(dbContext, entityType, body, branchId, upstream);
                outcome.Outcome.ShouldBe(SyncEventReadOutcome.Applicable, $"{streamId}#{outbox.StreamSeq}: {outcome.ErrorCode} {outcome.Detail}");
                await dbContext.SaveChangesAsync();
            }

            dbContext.ChangeTracker.Clear();
        }
    }

    private async Task<List<string>> DifferencesAsync(CloudDatabase cloud, Type aggregateType, Guid id)
    {
        List<string> differences = null!;
        using (GetRequiredService<ICurrentTenant>().Change(_tenantId))
        using (GetRequiredService<IDataFilter>().Disable<IMultiOrganizationUnit>())
        using (GetRequiredService<IDataFilter>().Disable<ISoftDelete>())
        {
            await WithUnitOfWorkAsync(async () =>
            {
                var boxContext = await BootstrapDbContextResolver.GetDbContextAsync(ServiceProvider, aggregateType);
                var boxEntity = await boxContext.FindAsync(aggregateType, id);
                var cloudContext = cloud.For(aggregateType);
                var cloudEntity = await cloudContext.FindAsync(aggregateType, id);

                boxEntity.ShouldNotBeNull();
                cloudEntity.ShouldNotBeNull();
                differences = AggregateComparer.Compare(boxContext.Entry(boxEntity), cloudContext.Entry(cloudEntity));
                cloudContext.ChangeTracker.Clear();
            });
        }

        return differences;
    }
}
