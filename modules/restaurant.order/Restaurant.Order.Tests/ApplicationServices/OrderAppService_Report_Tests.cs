using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Claims;
using System.Text;
using System.Threading.Tasks;
using Restaurant.Order.Dtos;
using Restaurant.Order.Entities;
using Restaurant.Order.Services;
using Restaurant.Order.Tests.Fakes;
using Restaurant.Products.Entities;
using Restaurant.Products.Enums;
using Restaurant.Shared.Data;
using Restaurant.Shared.Enums;
using Restaurant.Shared.Organizations;
using Shouldly;
using Volo.Abp.Domain.Repositories;
using Volo.Abp.Identity;
using Volo.Abp.Security.Claims;
using Volo.Abp.Users;
using Xunit;
using OrderEntity = Restaurant.Order.Entities.Order;

namespace Restaurant.Order.Tests.ApplicationServices;

/// <summary>bkz. REST-221 - adisyon raporu (liste/detay), açık adisyon listesi ve dışa aktarım.</summary>
public class OrderAppService_Report_Tests : OrderIntegrationTestBase
{
    private readonly IOrderAppService _orderAppService;
    private readonly IOrderReportAppService _orderReportAppService;
    private readonly IRepository<OrganizationUnit, Guid> _organizationUnitRepository;
    private readonly IRepository<Table, Guid> _tableRepository;
    private readonly IRepository<Product, Guid> _productRepository;
    private readonly IRepository<ProductVariant, Guid> _productVariantRepository;
    private readonly IRepository<ProductOrganizationUnit, Guid> _productOrganizationUnitRepository;
    private readonly IRepository<OrderEntity, Guid> _orderRepository;
    private readonly IRepository<Campaign, Guid> _campaignRepository;
    private readonly ICurrentOrganizationUnit _currentOu;
    private readonly ICurrentPrincipalAccessor _currentPrincipalAccessor;
    private readonly FakeCashSessionGuard _fakeCashSessionGuard;

    public OrderAppService_Report_Tests()
    {
        _orderAppService = GetRequiredService<IOrderAppService>();
        _orderReportAppService = GetRequiredService<IOrderReportAppService>();
        _organizationUnitRepository = GetRequiredService<IRepository<OrganizationUnit, Guid>>();
        _tableRepository = GetRequiredService<IRepository<Table, Guid>>();
        _productRepository = GetRequiredService<IRepository<Product, Guid>>();
        _productVariantRepository = GetRequiredService<IRepository<ProductVariant, Guid>>();
        _productOrganizationUnitRepository = GetRequiredService<IRepository<ProductOrganizationUnit, Guid>>();
        _campaignRepository = GetRequiredService<IRepository<Campaign, Guid>>();
        _orderRepository = GetRequiredService<IRepository<OrderEntity, Guid>>();
        _currentOu = GetRequiredService<ICurrentOrganizationUnit>();
        _currentPrincipalAccessor = GetRequiredService<ICurrentPrincipalAccessor>();
        _fakeCashSessionGuard = (FakeCashSessionGuard)GetRequiredService<ICashSessionGuard>();
    }

    private IDisposable SetCurrentUser(Guid userId)
    {
        var identity = new ClaimsIdentity();
        identity.AddClaim(new Claim(AbpClaimTypes.UserId, userId.ToString()));
        return _currentPrincipalAccessor.Change(new ClaimsPrincipal(identity));
    }

    private async Task<OrganizationUnit> CreateBranchAsync(string code)
    {
        var branch = new OrganizationUnit(Guid.NewGuid(), "Test Branch " + code);
        typeof(OrganizationUnit).GetProperty(nameof(OrganizationUnit.Code))!.SetValue(branch, code);
        return await _organizationUnitRepository.InsertAsync(branch, autoSave: true);
    }

    private async Task<ProductVariant> CreateSellableProductAsync(Guid organizationUnitId, decimal price)
    {
        var product = new Product(
            Guid.NewGuid(), $"Product-{Guid.NewGuid():N}", $"SKU-{Guid.NewGuid():N}".Substring(0, 15), Guid.NewGuid());
        await _productRepository.InsertAsync(product, autoSave: true);

        var variant = new ProductVariant(
            Guid.NewGuid(), product.Id, name: null, code: $"VAR-{Guid.NewGuid():N}".Substring(0, 15),
            price: price, unit: "adet", currency: "TRY", isDefault: true);
        // bkz. OrderAppService_Tests.GetListAsync_Should_Include_Product_Display_Details_On_Lines -
        // DeliverLinesDirectlyAsync yalnızca StockMode≠Recipe varyantlarda çalışır.
        variant.SetStockMode(ProductStockMode.Composite, null, null, null);
        await _productVariantRepository.InsertAsync(variant, autoSave: true);

        var link = new ProductOrganizationUnit(Guid.NewGuid(), variant.Id, organizationUnitId);
        link.Enable();
        await _productOrganizationUnitRepository.InsertAsync(link, autoSave: true);

        return variant;
    }

    /// <summary>
    /// Tam kapanmış (Teslim + tam ödenmiş) bir sipariş oluşturur ve CreationTime'ı (audit alanı,
    /// AppService'ten set edilemez) reflection ile geçmişe damgalar - bkz. CreateBranchAsync'teki
    /// OrganizationUnit.Code İLE AYNI teknik. İş günü aralığı testleri için gerekli. TÜM AppService
    /// çağrıları TEK bir WithUnitOfWorkAsync İÇİNDE (bkz. OrderAppService_Tests.SetCurrentUser
    /// açıklaması) - Payment artık owned DEĞİL (REST-217), ayrı bir UOW'daki taze GetAsync onu
    /// Include etmeden döner; AYNI UOW içinde tracked entity kalması CloseAsync'in
    /// CalculateAmountPaid()'i doğru görmesini sağlar.
    /// </summary>
    private async Task<OrderDto> CreateClosedOrderAsync(
        Guid branchId, Guid variantId, Guid userId, decimal quantity, DateTime creationTime,
        int serviceType = (int)ServiceType.Takeaway, Guid? tableId = null, int salesChannel = (int)SalesChannel.InStore)
    {
        OrderDto order = null!;

        await WithUnitOfWorkAsync(async () =>
        {
            using (SetCurrentUser(userId))
            {
                order = await _orderAppService.CreateAsync(new CreateOrderDto
                {
                    ServiceType = serviceType,
                    TableId = tableId,
                    SalesChannel = salesChannel
                });

                order = await _orderAppService.AddLineAsync(order.Id, new AddOrderLineDto
                {
                    ProductVariantId = variantId,
                    Quantity = quantity
                });

                order = await _orderAppService.DeliverLinesDirectlyAsync(order.Id, new OrderLineIdsDto
                {
                    LineIds = order.Lines.Select(l => l.Id).ToList()
                });

                order = await _orderAppService.AddPaymentAsync(order.Id, new AddPaymentDto
                {
                    PaymentType = PaymentType.Card,
                    Amount = order.TotalAmount,
                    Tip = 0m
                });

                order = await _orderAppService.CloseAsync(order.Id);
            }
        });

        await WithUnitOfWorkAsync(async () =>
        {
            var entity = await _orderRepository.GetAsync(order.Id);
            typeof(OrderEntity).GetProperty(nameof(OrderEntity.CreationTime))!.SetValue(entity, creationTime);
            await _orderRepository.UpdateAsync(entity, autoSave: true);
        });

        return order;
    }

    [Fact]
    public async Task GetOrderReportListAsync_Should_Only_Return_Orders_Within_The_BusinessDay_Range()
    {
        var branch = await CreateBranchAsync("REP-BD");
        _currentOu.Change(branch.Id);
        var variant = await CreateSellableProductAsync(branch.Id, price: 50m);
        var userId = Guid.NewGuid();

        // Varsayılan gün başlangıcı 06:00 (bkz. BranchDaySettings.DefaultDayStartHour) - 23 Ağustos
        // iş günü [23 Ağustos 06:00, 24 Ağustos 06:00) aralığına düşer.
        var inRange = await CreateClosedOrderAsync(
            branch.Id, variant.Id, userId, quantity: 1,
            creationTime: new DateTime(2026, 8, 23, 10, 0, 0, DateTimeKind.Utc));

        // Önceki iş gününe ait (24 saatten fazla önce).
        await CreateClosedOrderAsync(
            branch.Id, variant.Id, userId, quantity: 1,
            creationTime: new DateTime(2026, 8, 22, 10, 0, 0, DateTimeKind.Utc));

        await WithUnitOfWorkAsync(async () =>
        {
            var result = await _orderReportAppService.GetOrderReportListAsync(new GetOrderReportListInput
            {
                OrganizationUnitId = branch.Id,
                FromBusinessDate = new DateOnly(2026, 8, 23),
                ToBusinessDate = new DateOnly(2026, 8, 23)
            });

            result.TotalCount.ShouldBe(1);
            result.Items.Single().Id.ShouldBe(inRange.Id);
        });
    }

    [Fact]
    public async Task GetOrderReportListAsync_Should_Compute_Gross_Discount_Net_And_Payment_Breakdown()
    {
        var branch = await CreateBranchAsync("REP-AMT");
        _currentOu.Change(branch.Id);
        var variant = await CreateSellableProductAsync(branch.Id, price: 100m);
        var userId = Guid.NewGuid();
        var creationTime = new DateTime(2026, 8, 23, 12, 0, 0, DateTimeKind.Utc);

        OrderDto order = null!;

        await WithUnitOfWorkAsync(async () =>
        {
            using (SetCurrentUser(userId))
            {
                order = await _orderAppService.CreateAsync(new CreateOrderDto
                {
                    ServiceType = (int)ServiceType.Takeaway,
                    SalesChannel = (int)SalesChannel.InStore
                });

                // 2 satır: biri normal teslim, biri İkram (Comp) - bkz. Jira kural "İptal/İkram/Zayi
                // satırları gizlenmez, işaretlenerek gösterilir".
                order = await _orderAppService.AddLineAsync(order.Id, new AddOrderLineDto { ProductVariantId = variant.Id, Quantity = 1 });
                order = await _orderAppService.AddLineAsync(order.Id, new AddOrderLineDto { ProductVariantId = variant.Id, Quantity = 1 });

                order = await _orderAppService.DeliverLinesDirectlyAsync(order.Id, new OrderLineIdsDto
                {
                    LineIds = order.Lines.Select(l => l.Id).ToList()
                });

                var compLineId = order.Lines.First().Id;
                order = await _orderAppService.CompLineAsync(order.Id, compLineId);

                // Kalan satırın (100) tamamı ödenir - Comp satır zaten 0'a düşmüştür.
                order = await _orderAppService.AddPaymentAsync(order.Id, new AddPaymentDto
                {
                    PaymentType = PaymentType.Cash,
                    Amount = order.TotalAmount,
                    Tip = 0m
                });

                order = await _orderAppService.CloseAsync(order.Id);
            }
        });

        await WithUnitOfWorkAsync(async () =>
        {
            var entity = await _orderRepository.GetAsync(order.Id);
            typeof(OrderEntity).GetProperty(nameof(OrderEntity.CreationTime))!.SetValue(entity, creationTime);
            await _orderRepository.UpdateAsync(entity, autoSave: true);
        });

        await WithUnitOfWorkAsync(async () =>
        {
            var result = await _orderReportAppService.GetOrderReportListAsync(new GetOrderReportListInput
            {
                OrganizationUnitId = branch.Id,
                FromBusinessDate = new DateOnly(2026, 8, 23),
                ToBusinessDate = new DateOnly(2026, 8, 23)
            });

            var item = result.Items.Single();
            item.LineCount.ShouldBe(2);
            // bkz. GetBusinessDaySalesSummaryAsync GrossLineAmount İLE AYNI formül - Comp satır DAHİL brüt.
            item.GrossAmount.ShouldBe(200m);
            item.NetAmount.ShouldBe(100m); // Comp satır 0'a çekilmiş NET tutar.
            item.OpenedByUserId.ShouldBe(userId);
            item.ClosedAt.ShouldNotBeNull();
            item.PaymentBreakdown.ShouldContainKeyAndValue((int)PaymentType.Cash, 100m);
        });
    }

    [Fact]
    public async Task GetOrderReportListAsync_Should_Filter_By_Table_And_ServiceType()
    {
        var branch = await CreateBranchAsync("REP-FLT");
        _currentOu.Change(branch.Id);
        var variant = await CreateSellableProductAsync(branch.Id, price: 20m);
        var userId = Guid.NewGuid();
        var table = new Table(Guid.NewGuid(), branch.Id, "T1");
        await _tableRepository.InsertAsync(table, autoSave: true);
        var creationTime = new DateTime(2026, 8, 23, 12, 0, 0, DateTimeKind.Utc);

        var dineIn = await CreateClosedOrderAsync(
            branch.Id, variant.Id, userId, quantity: 1, creationTime,
            serviceType: (int)ServiceType.DineIn, tableId: table.Id);
        await CreateClosedOrderAsync(
            branch.Id, variant.Id, userId, quantity: 1, creationTime,
            serviceType: (int)ServiceType.Takeaway);

        await WithUnitOfWorkAsync(async () =>
        {
            var byTable = await _orderReportAppService.GetOrderReportListAsync(new GetOrderReportListInput
            {
                OrganizationUnitId = branch.Id,
                FromBusinessDate = new DateOnly(2026, 8, 23),
                ToBusinessDate = new DateOnly(2026, 8, 23),
                TableId = table.Id
            });
            byTable.TotalCount.ShouldBe(1);
            byTable.Items.Single().Id.ShouldBe(dineIn.Id);
            byTable.Items.Single().TableNumber.ShouldBe("T1");

            var byServiceType = await _orderReportAppService.GetOrderReportListAsync(new GetOrderReportListInput
            {
                OrganizationUnitId = branch.Id,
                FromBusinessDate = new DateOnly(2026, 8, 23),
                ToBusinessDate = new DateOnly(2026, 8, 23),
                ServiceType = (int)ServiceType.Takeaway
            });
            byServiceType.TotalCount.ShouldBe(1);
            byServiceType.Items.Single().Id.ShouldNotBe(dineIn.Id);
        });
    }

    [Fact]
    public async Task GetReportDetailAsync_Should_Return_Lines_With_Modifiers_Discount_Status_And_Payments()
    {
        var branch = await CreateBranchAsync("REP-DET");
        _currentOu.Change(branch.Id);
        var variant = await CreateSellableProductAsync(branch.Id, price: 100m);
        var userId = Guid.NewGuid();
        var table = new Table(Guid.NewGuid(), branch.Id, "T5");
        await _tableRepository.InsertAsync(table, autoSave: true);

        OrderDto order = null!;

        await WithUnitOfWorkAsync(async () =>
        {
            using (SetCurrentUser(userId))
            {
                order = await _orderAppService.CreateAsync(new CreateOrderDto
                {
                    ServiceType = (int)ServiceType.DineIn,
                    TableId = table.Id,
                    SalesChannel = (int)SalesChannel.InStore
                });

                order = await _orderAppService.AddLineAsync(order.Id, new AddOrderLineDto { ProductVariantId = variant.Id, Quantity = 1 });
                order = await _orderAppService.ApplyDiscountAsync(order.Id, new ApplyDiscountDto { Amount = 10m });
                order = await _orderAppService.DeliverLinesDirectlyAsync(order.Id, new OrderLineIdsDto
                {
                    LineIds = order.Lines.Select(l => l.Id).ToList()
                });
                order = await _orderAppService.AddPaymentAsync(order.Id, new AddPaymentDto
                {
                    PaymentType = PaymentType.Card,
                    Amount = order.TotalAmount,
                    Tip = 0m
                });
                order = await _orderAppService.CloseAsync(order.Id);
            }
        });

        await WithUnitOfWorkAsync(async () =>
        {
            var detail = await _orderReportAppService.GetReportDetailAsync(order.Id);

            detail.TableNumber.ShouldBe("T5");
            detail.OpenedByUserId.ShouldBe(userId);
            detail.ClosedAt.ShouldNotBeNull();
            detail.Lines.Single().DiscountAmount.ShouldBe(10m);
            detail.Lines.Single().Status.ShouldBe(OrderLineStatus.Delivered);
            detail.Lines.Single().ProductVariantName.ShouldNotBeNullOrEmpty();
            detail.Payments.Single().Type.ShouldBe(PaymentType.Card);
        });
    }

    [Fact]
    public async Task GetOpenOrdersAsync_Should_Flag_Long_Open_Orders_And_Exclude_Closed_Orders()
    {
        var branch = await CreateBranchAsync("REP-OPEN");
        _currentOu.Change(branch.Id);
        var userId = Guid.NewGuid();

        OrderDto longOpenOrder = null!;
        OrderDto recentOrder = null!;

        await WithUnitOfWorkAsync(async () =>
        {
            using (SetCurrentUser(userId))
            {
                longOpenOrder = await _orderAppService.CreateAsync(new CreateOrderDto
                {
                    ServiceType = (int)ServiceType.Takeaway,
                    SalesChannel = (int)SalesChannel.InStore
                });
                recentOrder = await _orderAppService.CreateAsync(new CreateOrderDto
                {
                    ServiceType = (int)ServiceType.Takeaway,
                    SalesChannel = (int)SalesChannel.InStore
                });
            }
        });

        // Varsayılan eşik 120 dakika (bkz. OrderSettingDefinitionProvider) - 200 dakika önceye damgala.
        await WithUnitOfWorkAsync(async () =>
        {
            var longOpenEntity = await _orderRepository.GetAsync(longOpenOrder.Id);
            typeof(OrderEntity).GetProperty(nameof(OrderEntity.CreationTime))!.SetValue(
                longOpenEntity, DateTime.UtcNow.AddMinutes(-200));
            await _orderRepository.UpdateAsync(longOpenEntity, autoSave: true);
        });

        // Kapalı bir sipariş de oluşturup listede GÖRÜNMEDİĞİNİ doğrula.
        var variant = await CreateSellableProductAsync(branch.Id, price: 10m);
        await CreateClosedOrderAsync(branch.Id, variant.Id, userId, quantity: 1, DateTime.UtcNow);

        await WithUnitOfWorkAsync(async () =>
        {
            var result = await _orderReportAppService.GetOpenOrdersAsync(new GetOpenOrdersInput { OrganizationUnitId = branch.Id });

            result.Count.ShouldBe(2);
            var longOpenDto = result.Single(o => o.Id == longOpenOrder.Id);
            longOpenDto.IsLongOpen.ShouldBeTrue();
            longOpenDto.ElapsedMinutes.ShouldBeGreaterThanOrEqualTo(200);

            var recentDto = result.Single(o => o.Id == recentOrder.Id);
            recentDto.IsLongOpen.ShouldBeFalse();
        });
    }

    [Fact]
    public async Task ExportOrderReportAsync_Should_Return_Csv_With_Header_And_Rows()
    {
        var branch = await CreateBranchAsync("REP-CSV");
        _currentOu.Change(branch.Id);
        var variant = await CreateSellableProductAsync(branch.Id, price: 30m);
        var userId = Guid.NewGuid();

        await CreateClosedOrderAsync(
            branch.Id, variant.Id, userId, quantity: 1,
            creationTime: new DateTime(2026, 8, 23, 12, 0, 0, DateTimeKind.Utc));

        await WithUnitOfWorkAsync(async () =>
        {
            var csvBytes = await _orderReportAppService.ExportOrderReportAsync(new GetOrderReportListInput
            {
                OrganizationUnitId = branch.Id,
                FromBusinessDate = new DateOnly(2026, 8, 23),
                ToBusinessDate = new DateOnly(2026, 8, 23)
            });

            var csv = Encoding.UTF8.GetString(csvBytes);
            var lines = csv.Split('\n', StringSplitOptions.RemoveEmptyEntries);

            lines[0].ShouldStartWith("OrderId,OrderNumber,TableNumber");
            lines.Length.ShouldBe(2);
        });
    }

    /// <summary>bkz. REST-222 - SalesReportAppService'in (Shared modülü) ham veri kaynağı.</summary>
    [Fact]
    public async Task GetBusinessDayLineSalesAsync_Should_Categorize_Lines_As_Sold_Or_Comp()
    {
        var branch = await CreateBranchAsync("REP-LS");
        _currentOu.Change(branch.Id);
        var variant = await CreateSellableProductAsync(branch.Id, price: 100m);
        var userId = Guid.NewGuid();
        var creationTime = new DateTime(2026, 8, 23, 12, 0, 0, DateTimeKind.Utc);

        OrderDto order = null!;

        await WithUnitOfWorkAsync(async () =>
        {
            using (SetCurrentUser(userId))
            {
                order = await _orderAppService.CreateAsync(new CreateOrderDto
                {
                    ServiceType = (int)ServiceType.Takeaway,
                    SalesChannel = (int)SalesChannel.InStore
                });

                order = await _orderAppService.AddLineAsync(order.Id, new AddOrderLineDto { ProductVariantId = variant.Id, Quantity = 2 });
                order = await _orderAppService.AddLineAsync(order.Id, new AddOrderLineDto { ProductVariantId = variant.Id, Quantity = 1 });

                order = await _orderAppService.DeliverLinesDirectlyAsync(order.Id, new OrderLineIdsDto
                {
                    LineIds = order.Lines.Select(l => l.Id).ToList()
                });

                var compLineId = order.Lines.First().Id; // Quantity=2 olan satır İkram edilecek.
                order = await _orderAppService.CompLineAsync(order.Id, compLineId);

                order = await _orderAppService.AddPaymentAsync(order.Id, new AddPaymentDto
                {
                    PaymentType = PaymentType.Card,
                    Amount = order.TotalAmount,
                    Tip = 0m
                });

                order = await _orderAppService.CloseAsync(order.Id);
            }
        });

        await WithUnitOfWorkAsync(async () =>
        {
            var entity = await _orderRepository.GetAsync(order.Id);
            typeof(OrderEntity).GetProperty(nameof(OrderEntity.CreationTime))!.SetValue(entity, creationTime);
            await _orderRepository.UpdateAsync(entity, autoSave: true);
        });

        await WithUnitOfWorkAsync(async () =>
        {
            var lineSales = await _orderReportAppService.GetBusinessDayLineSalesAsync(
                branch.Id,
                new DateTime(2026, 8, 23, 0, 0, 0, DateTimeKind.Utc),
                new DateTime(2026, 8, 24, 0, 0, 0, DateTimeKind.Utc));

            lineSales.Lines.Count.ShouldBe(2);

            var soldLine = lineSales.Lines.Single(l => l.Category == "Sold");
            soldLine.Quantity.ShouldBe(1m);
            soldLine.GrossAmount.ShouldBe(100m);
            // bkz. ProductSettings.DefaultTaxRatePercentage - varsayılan %10 KDV, LineTotal(=100) - TaxAmount(=9.09).
            soldLine.NetExcludingVatAmount.ShouldBe(90.91m);

            var compLine = lineSales.Lines.Single(l => l.Category == "Comp");
            compLine.Quantity.ShouldBe(2m);
            compLine.GrossAmount.ShouldBe(200m); // indirimsiz brüt, İkram'a rağmen görünür kalır.
            compLine.NetExcludingVatAmount.ShouldBe(0m); // LineTotal İkram'da 0'a çekilir.
        });
    }

    /// <summary>bkz. REST-228 - kampanya otomatik uygulanır (OrderManager.RecalculateCampaignDiscountsAsync), kullanım/indirim/marj kırılımı doğrulanır.</summary>
    [Fact]
    public async Task GetCampaignUsageReportAsync_Should_Report_Campaign_Usage_With_Margin()
    {
        var branch = await CreateBranchAsync("CMP-USE");
        _currentOu.Change(branch.Id);
        var variant = await CreateSellableProductAsync(branch.Id, price: 100m);
        var userId = Guid.NewGuid();
        var creationTime = new DateTime(2026, 8, 23, 12, 0, 0, DateTimeKind.Utc);

        OrderDto order = null!;

        await WithUnitOfWorkAsync(async () =>
        {
            // Kısıtsız (tüm ürün/şube/kanal, süresiz) %10 kampanya - IsApplicableToVariant/IsValidAt
            // varsayılan olarak true döner (bkz. Campaign sınıf üstü açıklaması).
            var campaign = new Campaign(Guid.NewGuid(), "Hafta Sonu %10", "CMP-WKD10", CampaignDiscountType.Percentage, 10m);
            await _campaignRepository.InsertAsync(campaign, autoSave: true);

            using (SetCurrentUser(userId))
            {
                order = await _orderAppService.CreateAsync(new CreateOrderDto
                {
                    ServiceType = (int)ServiceType.Takeaway,
                    SalesChannel = (int)SalesChannel.InStore
                });

                // AddLineAsync, OrderManager.RecalculateCampaignDiscountsAsync'i TETİKLER - kampanya
                // otomatik uygulanmalı (manuel ApplyDiscountAsync çağrılmıyor).
                order = await _orderAppService.AddLineAsync(order.Id, new AddOrderLineDto { ProductVariantId = variant.Id, Quantity = 1 });
                order.Lines.Single().DiscountAmount.ShouldBe(10m); // %10 * 100 - kampanya gerçekten uygulanmış olmalı.

                order = await _orderAppService.DeliverLinesDirectlyAsync(order.Id, new OrderLineIdsDto
                {
                    LineIds = order.Lines.Select(l => l.Id).ToList()
                });

                order = await _orderAppService.AddPaymentAsync(order.Id, new AddPaymentDto
                {
                    PaymentType = PaymentType.Card,
                    Amount = order.TotalAmount,
                    Tip = 0m
                });

                order = await _orderAppService.CloseAsync(order.Id);
            }
        });

        await WithUnitOfWorkAsync(async () =>
        {
            var entity = await _orderRepository.GetAsync(order.Id);
            typeof(OrderEntity).GetProperty(nameof(OrderEntity.CreationTime))!.SetValue(entity, creationTime);
            await _orderRepository.UpdateAsync(entity, autoSave: true);
        });

        await WithUnitOfWorkAsync(async () =>
        {
            var report = await _orderReportAppService.GetCampaignUsageReportAsync(new GetCampaignUsageReportInput
            {
                OrganizationUnitId = branch.Id,
                FromBusinessDate = new DateOnly(2026, 8, 23),
                ToBusinessDate = new DateOnly(2026, 8, 23)
            });

            var campaignItem = report.Campaigns.ShouldHaveSingleItem();
            campaignItem.CampaignName.ShouldBe("Hafta Sonu %10");
            campaignItem.Financials.LineCount.ShouldBe(1);
            campaignItem.Financials.DiscountAmount.ShouldBe(10m);
            // LineTotal(90) - TaxAmount(varsayılan %10 KDV -> 8.18) = 81.82
            campaignItem.Financials.NetRevenueExcludingVat.ShouldBe(81.82m);
            campaignItem.TopVariants.Single().ProductVariantId.ShouldBe(variant.Id);
            campaignItem.DailyTrend.Single().UsageCount.ShouldBe(1);

            report.NoDiscount.LineCount.ShouldBe(0);
            report.ManualDiscounts.LineCount.ShouldBe(0);
        });
    }

    [Fact]
    public async Task GetCampaignUsageReportAsync_Should_Separate_Manual_Discount_From_NoDiscount_Baseline()
    {
        var branch = await CreateBranchAsync("CMP-MAN");
        _currentOu.Change(branch.Id);
        var variant = await CreateSellableProductAsync(branch.Id, price: 100m);
        var userId = Guid.NewGuid();
        var creationTime = new DateTime(2026, 8, 23, 12, 0, 0, DateTimeKind.Utc);

        // bkz. Jira kuralı - manuel indirim (kampanya YOK, personel elle indirim uyguladı) ve hiç
        // indirimsiz satış AYRI raporlanmalı.
        OrderDto manualOrder = null!;
        OrderDto plainOrder = null!;

        await WithUnitOfWorkAsync(async () =>
        {
            using (SetCurrentUser(userId))
            {
                manualOrder = await _orderAppService.CreateAsync(new CreateOrderDto { ServiceType = (int)ServiceType.Takeaway, SalesChannel = (int)SalesChannel.InStore });
                manualOrder = await _orderAppService.AddLineAsync(manualOrder.Id, new AddOrderLineDto { ProductVariantId = variant.Id, Quantity = 1 });
                manualOrder = await _orderAppService.ApplyDiscountAsync(manualOrder.Id, new ApplyDiscountDto { Amount = 15m });
                manualOrder = await _orderAppService.DeliverLinesDirectlyAsync(manualOrder.Id, new OrderLineIdsDto { LineIds = manualOrder.Lines.Select(l => l.Id).ToList() });
                manualOrder = await _orderAppService.AddPaymentAsync(manualOrder.Id, new AddPaymentDto { PaymentType = PaymentType.Card, Amount = manualOrder.TotalAmount, Tip = 0m });
                manualOrder = await _orderAppService.CloseAsync(manualOrder.Id);

                plainOrder = await _orderAppService.CreateAsync(new CreateOrderDto { ServiceType = (int)ServiceType.Takeaway, SalesChannel = (int)SalesChannel.InStore });
                plainOrder = await _orderAppService.AddLineAsync(plainOrder.Id, new AddOrderLineDto { ProductVariantId = variant.Id, Quantity = 1 });
                plainOrder = await _orderAppService.DeliverLinesDirectlyAsync(plainOrder.Id, new OrderLineIdsDto { LineIds = plainOrder.Lines.Select(l => l.Id).ToList() });
                plainOrder = await _orderAppService.AddPaymentAsync(plainOrder.Id, new AddPaymentDto { PaymentType = PaymentType.Card, Amount = plainOrder.TotalAmount, Tip = 0m });
                plainOrder = await _orderAppService.CloseAsync(plainOrder.Id);
            }
        });

        await WithUnitOfWorkAsync(async () =>
        {
            foreach (var id in new[] { manualOrder.Id, plainOrder.Id })
            {
                var entity = await _orderRepository.GetAsync(id);
                typeof(OrderEntity).GetProperty(nameof(OrderEntity.CreationTime))!.SetValue(entity, creationTime);
                await _orderRepository.UpdateAsync(entity, autoSave: true);
            }
        });

        await WithUnitOfWorkAsync(async () =>
        {
            var report = await _orderReportAppService.GetCampaignUsageReportAsync(new GetCampaignUsageReportInput
            {
                OrganizationUnitId = branch.Id,
                FromBusinessDate = new DateOnly(2026, 8, 23),
                ToBusinessDate = new DateOnly(2026, 8, 23)
            });

            report.Campaigns.ShouldBeEmpty();
            report.ManualDiscounts.LineCount.ShouldBe(1);
            report.ManualDiscounts.DiscountAmount.ShouldBe(15m);
            report.NoDiscount.LineCount.ShouldBe(1);
            report.NoDiscount.DiscountAmount.ShouldBe(0m);
        });
    }

    /// <summary>
    /// bkz. REST-225 - üç tür ayrı ayrı, zayi sebebi dağılımı, ürün kırılımı ve kişi bazında ORAN
    /// (mutlak sayı değil) + sıra dışı davranış vurgusu (ortalama + 1 std sapma).
    /// </summary>
    [Fact]
    public async Task GetVoidCompWasteReportAsync_Should_Summarize_By_Type_Reason_Staff_Ratio_And_Product()
    {
        var branch = await CreateBranchAsync("VCW-1");
        _currentOu.Change(branch.Id);
        var variant = await CreateSellableProductAsync(branch.Id, price: 50m);
        var staffA = Guid.NewGuid();
        var staffB = Guid.NewGuid();
        var staffC = Guid.NewGuid();
        var creationTime = new DateTime(2026, 8, 23, 12, 0, 0, DateTimeKind.Utc);
        var allOrderIds = new List<Guid>();

        await WithUnitOfWorkAsync(async () =>
        {
            // StaffA: 2 siparişin İKİSİNDE de İkram var (%100 - sıra dışı olmalı).
            using (SetCurrentUser(staffA))
            {
                for (var i = 0; i < 2; i++)
                {
                    var order = await _orderAppService.CreateAsync(new CreateOrderDto { ServiceType = (int)ServiceType.Takeaway, SalesChannel = (int)SalesChannel.InStore });
                    order = await _orderAppService.AddLineAsync(order.Id, new AddOrderLineDto { ProductVariantId = variant.Id, Quantity = 1 });
                    order = await _orderAppService.DeliverLinesDirectlyAsync(order.Id, new OrderLineIdsDto { LineIds = order.Lines.Select(l => l.Id).ToList() });
                    order = await _orderAppService.CompLineAsync(order.Id, order.Lines.Single().Id);
                    allOrderIds.Add(order.Id);
                }
            }

            // StaffB: 2 sipariş, hiç İkram/Zayi/İptal YOK - karşılaştırma tabanı.
            using (SetCurrentUser(staffB))
            {
                for (var i = 0; i < 2; i++)
                {
                    var order = await _orderAppService.CreateAsync(new CreateOrderDto { ServiceType = (int)ServiceType.Takeaway, SalesChannel = (int)SalesChannel.InStore });
                    allOrderIds.Add(order.Id);
                }
            }

            // StaffC: 2 sipariş, birinde bir satır ZAYİ (sebep: CookingError).
            using (SetCurrentUser(staffC))
            {
                var wasteOrder = await _orderAppService.CreateAsync(new CreateOrderDto { ServiceType = (int)ServiceType.Takeaway, SalesChannel = (int)SalesChannel.InStore });
                wasteOrder = await _orderAppService.AddLineAsync(wasteOrder.Id, new AddOrderLineDto { ProductVariantId = variant.Id, Quantity = 1 });
                wasteOrder = await _orderAppService.DeliverLinesDirectlyAsync(wasteOrder.Id, new OrderLineIdsDto { LineIds = wasteOrder.Lines.Select(l => l.Id).ToList() });
                wasteOrder = await _orderAppService.WasteLineAsync(wasteOrder.Id, wasteOrder.Lines.Single().Id, new WasteOrderLineDto { Reason = WasteReason.CookingError });
                allOrderIds.Add(wasteOrder.Id);

                var plainOrder = await _orderAppService.CreateAsync(new CreateOrderDto { ServiceType = (int)ServiceType.Takeaway, SalesChannel = (int)SalesChannel.InStore });
                allOrderIds.Add(plainOrder.Id);
            }
        });

        await WithUnitOfWorkAsync(async () =>
        {
            foreach (var id in allOrderIds)
            {
                var entity = await _orderRepository.GetAsync(id);
                typeof(OrderEntity).GetProperty(nameof(OrderEntity.CreationTime))!.SetValue(entity, creationTime);
                await _orderRepository.UpdateAsync(entity, autoSave: true);
            }
        });

        await WithUnitOfWorkAsync(async () =>
        {
            var report = await _orderReportAppService.GetVoidCompWasteReportAsync(new GetVoidCompWasteReportInput
            {
                OrganizationUnitId = branch.Id,
                FromBusinessDate = new DateOnly(2026, 8, 23),
                ToBusinessDate = new DateOnly(2026, 8, 23)
            });

            report.ByType.Single(t => t.Type == "Comp").LineCount.ShouldBe(2);
            report.ByType.Single(t => t.Type == "Waste").LineCount.ShouldBe(1);
            report.ByType.Single(t => t.Type == "Voided").LineCount.ShouldBe(0);

            var wasteReasonItem = report.ByWasteReason.ShouldHaveSingleItem();
            wasteReasonItem.WasteReason.ShouldBe((int)WasteReason.CookingError);
            wasteReasonItem.LineCount.ShouldBe(1);

            report.ByStaff.Count.ShouldBe(3);

            var staffAItem = report.ByStaff.Single(s => s.StaffUserId == staffA);
            staffAItem.TotalOrderCount.ShouldBe(2);
            staffAItem.CompOrderCount.ShouldBe(2);
            staffAItem.CompRatio.ShouldBe(100m);
            staffAItem.IsCompOutlier.ShouldBeTrue(); // bkz. Jira "sıra dışı davranış vurgusu"

            var staffBItem = report.ByStaff.Single(s => s.StaffUserId == staffB);
            staffBItem.CompRatio.ShouldBe(0m);
            staffBItem.IsCompOutlier.ShouldBeFalse();

            report.TopCompVariants.Single().ProductVariantId.ShouldBe(variant.Id);
            report.TopCompVariants.Single().LineCount.ShouldBe(2);
            report.TopWasteVariants.Single().LineCount.ShouldBe(1);
        });
    }

    [Fact]
    public async Task GetVoidCompWasteReportAsync_Should_Filter_By_StaffUserId()
    {
        var branch = await CreateBranchAsync("VCW-2");
        _currentOu.Change(branch.Id);
        var variant = await CreateSellableProductAsync(branch.Id, price: 50m);
        var staffA = Guid.NewGuid();
        var staffB = Guid.NewGuid();
        var creationTime = new DateTime(2026, 8, 23, 12, 0, 0, DateTimeKind.Utc);
        var orderIds = new List<Guid>();

        await WithUnitOfWorkAsync(async () =>
        {
            using (SetCurrentUser(staffA))
            {
                var order = await _orderAppService.CreateAsync(new CreateOrderDto { ServiceType = (int)ServiceType.Takeaway, SalesChannel = (int)SalesChannel.InStore });
                order = await _orderAppService.AddLineAsync(order.Id, new AddOrderLineDto { ProductVariantId = variant.Id, Quantity = 1 });
                order = await _orderAppService.VoidLineAsync(order.Id, order.Lines.Single().Id);
                orderIds.Add(order.Id);
            }

            using (SetCurrentUser(staffB))
            {
                var order = await _orderAppService.CreateAsync(new CreateOrderDto { ServiceType = (int)ServiceType.Takeaway, SalesChannel = (int)SalesChannel.InStore });
                orderIds.Add(order.Id);
            }
        });

        await WithUnitOfWorkAsync(async () =>
        {
            foreach (var id in orderIds)
            {
                var entity = await _orderRepository.GetAsync(id);
                typeof(OrderEntity).GetProperty(nameof(OrderEntity.CreationTime))!.SetValue(entity, creationTime);
                await _orderRepository.UpdateAsync(entity, autoSave: true);
            }
        });

        await WithUnitOfWorkAsync(async () =>
        {
            var report = await _orderReportAppService.GetVoidCompWasteReportAsync(new GetVoidCompWasteReportInput
            {
                OrganizationUnitId = branch.Id,
                FromBusinessDate = new DateOnly(2026, 8, 23),
                ToBusinessDate = new DateOnly(2026, 8, 23),
                StaffUserId = staffA
            });

            report.ByStaff.ShouldHaveSingleItem().StaffUserId.ShouldBe(staffA);
            report.ByType.Single(t => t.Type == "Voided").LineCount.ShouldBe(1);
        });
    }

    /// <summary>
    /// Tam Create->AddLine->Deliver->Pay->Close akışını çalıştırıp CreationTime/ClosedAt'ı (audit/
    /// domain alanları, AppService'ten set edilemez) reflection ile geçmişe damgalar - bkz.
    /// CreateClosedOrderAsync İLE AYNI teknik, ek olarak dakika hassasiyetli süre kontrolü için.
    /// </summary>
    private async Task<Guid> CreateClosedDineInSessionAsync(Guid tableId, Guid variantId, Guid userId, DateTime openedAt, DateTime closedAt)
    {
        Guid orderId = Guid.Empty;

        await WithUnitOfWorkAsync(async () =>
        {
            using (SetCurrentUser(userId))
            {
                var order = await _orderAppService.CreateAsync(new CreateOrderDto
                {
                    ServiceType = (int)ServiceType.DineIn,
                    TableId = tableId,
                    SalesChannel = (int)SalesChannel.InStore
                });

                order = await _orderAppService.AddLineAsync(order.Id, new AddOrderLineDto { ProductVariantId = variantId, Quantity = 1 });
                order = await _orderAppService.DeliverLinesDirectlyAsync(order.Id, new OrderLineIdsDto { LineIds = order.Lines.Select(l => l.Id).ToList() });
                order = await _orderAppService.AddPaymentAsync(order.Id, new AddPaymentDto { PaymentType = PaymentType.Card, Amount = order.TotalAmount, Tip = 0m });
                order = await _orderAppService.CloseAsync(order.Id);
                orderId = order.Id;
            }
        });

        await WithUnitOfWorkAsync(async () =>
        {
            var entity = await _orderRepository.GetAsync(orderId);
            typeof(OrderEntity).GetProperty(nameof(OrderEntity.CreationTime))!.SetValue(entity, openedAt);
            typeof(OrderEntity).GetProperty(nameof(OrderEntity.ClosedAt))!.SetValue(entity, closedAt);
            await _orderRepository.UpdateAsync(entity, autoSave: true);
        });

        return orderId;
    }

    /// <summary>bkz. REST-226 kabul kriteri - iş günü sınırını doğru geçmeli: 23:30 açılıp 00:40 kapanan adisyon 70 dakikadır, ikiye bölünmez.</summary>
    [Fact]
    public async Task GetTableTurnoverReportAsync_Should_Compute_Session_Duration_Correctly_Across_Midnight()
    {
        var branch = await CreateBranchAsync("TBL-MID");
        _currentOu.Change(branch.Id);
        var variant = await CreateSellableProductAsync(branch.Id, price: 60m);
        var table = new Table(Guid.NewGuid(), branch.Id, "T1");
        await _tableRepository.InsertAsync(table, autoSave: true);
        var userId = Guid.NewGuid();

        await CreateClosedDineInSessionAsync(
            table.Id, variant.Id, userId,
            openedAt: new DateTime(2026, 8, 23, 23, 30, 0, DateTimeKind.Utc),
            closedAt: new DateTime(2026, 8, 24, 0, 40, 0, DateTimeKind.Utc));

        await WithUnitOfWorkAsync(async () =>
        {
            // Varsayılan gün başlangıcı 06:00 - 23 Ağustos iş günü [23 Ağustos 06:00, 24 Ağustos 06:00)
            // aralığına düşer, açılış saati (23:30) bu aralığın İÇİNDE.
            var report = await _orderReportAppService.GetTableTurnoverReportAsync(new GetTableTurnoverReportInput
            {
                OrganizationUnitId = branch.Id,
                FromBusinessDate = new DateOnly(2026, 8, 23),
                ToBusinessDate = new DateOnly(2026, 8, 23)
            });

            var item = report.ByTable.Single(t => t.TableId == table.Id);
            item.NormalSessionCount.ShouldBe(1);
            item.OutlierSessionCount.ShouldBe(0);
            item.AverageSessionMinutes.ShouldBe(70m); // 23:30 -> 00:40, İKİYE BÖLÜNMEDEN.
        });
    }

    [Fact]
    public async Task GetTableTurnoverReportAsync_Should_Separate_Outliers_Still_Open_And_Only_Include_DineIn()
    {
        var branch = await CreateBranchAsync("TBL-FULL");
        _currentOu.Change(branch.Id);
        var variant = await CreateSellableProductAsync(branch.Id, price: 60m);
        var table1 = new Table(Guid.NewGuid(), branch.Id, "T1");
        table1.SetZone("Teras");
        await _tableRepository.InsertAsync(table1, autoSave: true);
        var table2 = new Table(Guid.NewGuid(), branch.Id, "T2");
        table2.SetZone("Teras");
        await _tableRepository.InsertAsync(table2, autoSave: true);
        var table3 = new Table(Guid.NewGuid(), branch.Id, "T3"); // Zone BİLEREK atanmamış.
        await _tableRepository.InsertAsync(table3, autoSave: true);
        var userId = Guid.NewGuid();
        var baseTime = new DateTime(2026, 8, 23, 10, 0, 0, DateTimeKind.Utc);

        // Table1: normal (40dk) + aşırı uzun (200dk, varsayılan eşik 150dk'yı aşıyor) + hâlâ açık.
        await CreateClosedDineInSessionAsync(table1.Id, variant.Id, userId, baseTime, baseTime.AddMinutes(40));
        await CreateClosedDineInSessionAsync(table1.Id, variant.Id, userId, baseTime.AddHours(1), baseTime.AddHours(1).AddMinutes(200));

        Guid stillOpenOrderId = Guid.Empty;
        await WithUnitOfWorkAsync(async () =>
        {
            using (SetCurrentUser(userId))
            {
                var order = await _orderAppService.CreateAsync(new CreateOrderDto { ServiceType = (int)ServiceType.DineIn, TableId = table1.Id, SalesChannel = (int)SalesChannel.InStore });
                stillOpenOrderId = order.Id;
            }
        });
        await WithUnitOfWorkAsync(async () =>
        {
            var entity = await _orderRepository.GetAsync(stillOpenOrderId);
            typeof(OrderEntity).GetProperty(nameof(OrderEntity.CreationTime))!.SetValue(entity, baseTime.AddHours(2));
            await _orderRepository.UpdateAsync(entity, autoSave: true);
        });

        // Table2: tek normal oturum (20dk).
        await CreateClosedDineInSessionAsync(table2.Id, variant.Id, userId, baseTime, baseTime.AddMinutes(20));

        // Table3: DineIn YOK - bir Takeaway sipariş var ama bu rapora HİÇ girmemeli (bkz. Jira kuralı).
        await CreateClosedOrderAsync(branch.Id, variant.Id, userId, quantity: 1, baseTime); // varsayılan ServiceType=Takeaway

        await WithUnitOfWorkAsync(async () =>
        {
            var report = await _orderReportAppService.GetTableTurnoverReportAsync(new GetTableTurnoverReportInput
            {
                OrganizationUnitId = branch.Id,
                FromBusinessDate = new DateOnly(2026, 8, 23),
                ToBusinessDate = new DateOnly(2026, 8, 23)
            });

            report.ByTable.Count.ShouldBe(3);
            report.StillOpenSessionCount.ShouldBe(1);

            var t1 = report.ByTable.Single(t => t.TableId == table1.Id);
            t1.OrderCount.ShouldBe(3);
            t1.NormalSessionCount.ShouldBe(1);
            t1.OutlierSessionCount.ShouldBe(1);
            t1.StillOpenSessionCount.ShouldBe(1);
            t1.AverageSessionMinutes.ShouldBe(40m); // aşırı uzun (200dk) HARİÇ tutulur.
            t1.Revenue.ShouldBe(120m); // 2 kapanmış sipariş * 60 (hâlâ açık olan 0 katkı verir).

            var t2 = report.ByTable.Single(t => t.TableId == table2.Id);
            t2.NormalSessionCount.ShouldBe(1);
            t2.AverageSessionMinutes.ShouldBe(20m);

            var t3 = report.ByTable.Single(t => t.TableId == table3.Id);
            t3.OrderCount.ShouldBe(0); // Takeaway siparişi HİÇ SAYILMADI.
            t3.Zone.ShouldBeNull();

            var terasZone = report.ByZone.Single(z => z.Zone == "Teras");
            terasZone.TableCount.ShouldBe(2);
            terasZone.OrderCount.ShouldBe(4);
            terasZone.AverageSessionMinutes.ShouldBe(30m); // (40 + 20) / 2 - masa bazlı ortalamaların ortalaması DEĞİL, tüm oturumların ağırlıklı ortalaması.
            terasZone.Revenue.ShouldBe(180m);

            var unassignedZone = report.ByZone.Single(z => z.Zone == null);
            unassignedZone.TableCount.ShouldBe(1);
            unassignedZone.OrderCount.ShouldBe(0);

            report.ByHour.Count.ShouldBe(24);
            report.ByHour.Sum(h => h.OccupiedMinutes).ShouldBeGreaterThan(0m);
        });
    }

    [Fact]
    public async Task ExportTableTurnoverReportAsync_Should_Return_Csv_With_Section_Headers()
    {
        var branch = await CreateBranchAsync("TBL-CSV");
        _currentOu.Change(branch.Id);
        var variant = await CreateSellableProductAsync(branch.Id, price: 40m);
        var table = new Table(Guid.NewGuid(), branch.Id, "T1");
        await _tableRepository.InsertAsync(table, autoSave: true);
        var userId = Guid.NewGuid();
        var baseTime = new DateTime(2026, 8, 23, 12, 0, 0, DateTimeKind.Utc);

        await CreateClosedDineInSessionAsync(table.Id, variant.Id, userId, baseTime, baseTime.AddMinutes(30));

        await WithUnitOfWorkAsync(async () =>
        {
            var csvBytes = await _orderReportAppService.ExportTableTurnoverReportAsync(new GetTableTurnoverReportInput
            {
                OrganizationUnitId = branch.Id,
                FromBusinessDate = new DateOnly(2026, 8, 23),
                ToBusinessDate = new DateOnly(2026, 8, 23)
            });

            var csv = Encoding.UTF8.GetString(csvBytes);
            csv.ShouldContain("== MASA ==");
            csv.ShouldContain("== BOLGE ==");
            csv.ShouldContain("== SAAT DILIMI ==");
            csv.ShouldContain("T1");
        });
    }

    /// <summary>bkz. REST-227 - bahşiş ölçümü: ödeme tipi/personel/saat kırılımı ve nakit bahşişin kasa etkisi.</summary>
    [Fact]
    public async Task GetTipReportAsync_Should_Summarize_By_PaymentType_Staff_And_Reflect_Cash_Setting()
    {
        var branch = await CreateBranchAsync("TIP-1");
        _currentOu.Change(branch.Id);
        var variant = await CreateSellableProductAsync(branch.Id, price: 100m);
        var staffA = Guid.NewGuid();
        var staffB = Guid.NewGuid();
        var creationTime = new DateTime(2026, 8, 23, 12, 0, 0, DateTimeKind.Utc);
        var orderIds = new List<Guid>();

        await WithUnitOfWorkAsync(async () =>
        {
            // StaffA: Nakit ödeme + 15 bahşiş.
            using (SetCurrentUser(staffA))
            {
                var order = await _orderAppService.CreateAsync(new CreateOrderDto { ServiceType = (int)ServiceType.Takeaway, SalesChannel = (int)SalesChannel.InStore });
                order = await _orderAppService.AddLineAsync(order.Id, new AddOrderLineDto { ProductVariantId = variant.Id, Quantity = 1 });
                order = await _orderAppService.DeliverLinesDirectlyAsync(order.Id, new OrderLineIdsDto { LineIds = order.Lines.Select(l => l.Id).ToList() });
                order = await _orderAppService.AddPaymentAsync(order.Id, new AddPaymentDto { PaymentType = PaymentType.Cash, Amount = order.TotalAmount, Tip = 15m });
                order = await _orderAppService.CloseAsync(order.Id);
                orderIds.Add(order.Id);
            }

            // StaffB: Kart ödeme + 10 bahşiş.
            using (SetCurrentUser(staffB))
            {
                var order = await _orderAppService.CreateAsync(new CreateOrderDto { ServiceType = (int)ServiceType.Takeaway, SalesChannel = (int)SalesChannel.InStore });
                order = await _orderAppService.AddLineAsync(order.Id, new AddOrderLineDto { ProductVariantId = variant.Id, Quantity = 1 });
                order = await _orderAppService.DeliverLinesDirectlyAsync(order.Id, new OrderLineIdsDto { LineIds = order.Lines.Select(l => l.Id).ToList() });
                order = await _orderAppService.AddPaymentAsync(order.Id, new AddPaymentDto { PaymentType = PaymentType.Card, Amount = order.TotalAmount, Tip = 10m });
                order = await _orderAppService.CloseAsync(order.Id);
                orderIds.Add(order.Id);
            }
        });

        await WithUnitOfWorkAsync(async () =>
        {
            foreach (var id in orderIds)
            {
                var entity = await _orderRepository.GetAsync(id);
                typeof(OrderEntity).GetProperty(nameof(OrderEntity.CreationTime))!.SetValue(entity, creationTime);
                await _orderRepository.UpdateAsync(entity, autoSave: true);
            }
        });

        await WithUnitOfWorkAsync(async () =>
        {
            var report = await _orderReportAppService.GetTipReportAsync(new GetTipReportInput
            {
                OrganizationUnitId = branch.Id,
                FromBusinessDate = new DateOnly(2026, 8, 23),
                ToBusinessDate = new DateOnly(2026, 8, 23)
            });

            report.TotalTipAmount.ShouldBe(25m);
            report.TotalRevenue.ShouldBe(200m); // 2 * 100
            report.TipToRevenueRatioPercent.ShouldBe(12.5m); // 25/200*100

            report.ByPaymentType.Single(p => p.PaymentType == (int)PaymentType.Cash).TipAmount.ShouldBe(15m);
            report.ByPaymentType.Single(p => p.PaymentType == (int)PaymentType.Card).TipAmount.ShouldBe(10m);
            report.CashTipAmount.ShouldBe(15m);

            report.ByStaff.Single(s => s.StaffUserId == staffA).TipAmount.ShouldBe(15m);
            report.ByStaff.Single(s => s.StaffUserId == staffB).TipAmount.ShouldBe(10m);

            // Saatlik dağılımın toplamı toplam bahşişle tutarlı olmalı (bkz. Jira "vardiya/saat bazında dağılım").
            report.ByHour.Sum(h => h.TipAmount).ShouldBe(25m);

            // bkz. SharedSettings.TipsCountTowardCash varsayılanı - rapor anlık değeri açıkça yansıtmalı.
            report.CashTipCountsTowardCashRegister.ShouldBeTrue();
        });
    }

    [Fact]
    public async Task ExportTipReportAsync_Should_Return_Csv_With_Section_Headers()
    {
        var branch = await CreateBranchAsync("TIP-CSV");
        _currentOu.Change(branch.Id);
        var variant = await CreateSellableProductAsync(branch.Id, price: 50m);
        var userId = Guid.NewGuid();
        var creationTime = new DateTime(2026, 8, 23, 12, 0, 0, DateTimeKind.Utc);
        var orderId = Guid.Empty;

        await WithUnitOfWorkAsync(async () =>
        {
            using (SetCurrentUser(userId))
            {
                var order = await _orderAppService.CreateAsync(new CreateOrderDto { ServiceType = (int)ServiceType.Takeaway, SalesChannel = (int)SalesChannel.InStore });
                order = await _orderAppService.AddLineAsync(order.Id, new AddOrderLineDto { ProductVariantId = variant.Id, Quantity = 1 });
                order = await _orderAppService.DeliverLinesDirectlyAsync(order.Id, new OrderLineIdsDto { LineIds = order.Lines.Select(l => l.Id).ToList() });
                order = await _orderAppService.AddPaymentAsync(order.Id, new AddPaymentDto { PaymentType = PaymentType.Cash, Amount = order.TotalAmount, Tip = 5m });
                order = await _orderAppService.CloseAsync(order.Id);
                orderId = order.Id;
            }
        });

        await WithUnitOfWorkAsync(async () =>
        {
            var entity = await _orderRepository.GetAsync(orderId);
            typeof(OrderEntity).GetProperty(nameof(OrderEntity.CreationTime))!.SetValue(entity, creationTime);
            await _orderRepository.UpdateAsync(entity, autoSave: true);
        });

        await WithUnitOfWorkAsync(async () =>
        {
            var csvBytes = await _orderReportAppService.ExportTipReportAsync(new GetTipReportInput
            {
                OrganizationUnitId = branch.Id,
                FromBusinessDate = new DateOnly(2026, 8, 23),
                ToBusinessDate = new DateOnly(2026, 8, 23)
            });

            var csv = Encoding.UTF8.GetString(csvBytes);
            csv.ShouldContain("== OZET ==");
            csv.ShouldContain("== ODEME TIPI ==");
            csv.ShouldContain("== PERSONEL ==");
            csv.ShouldContain("== SAAT DILIMI ==");
        });
    }

    /// <summary>bkz. REST-224 kabul kriteri - "01:00'deki satış önceki günün gecesine düşer" (gün İŞ GÜNÜNE göre kayar) AMA "saat, açılış anına göre gruplanır" (saat KAYMAZ).</summary>
    [Fact]
    public async Task GetHourlyDensityFactsAsync_Should_Attribute_Early_Morning_Order_To_Previous_Business_Day_But_Keep_Raw_Hour()
    {
        var branch = await CreateBranchAsync("DENS-1");
        _currentOu.Change(branch.Id);
        var variant = await CreateSellableProductAsync(branch.Id, price: 80m);
        var userId = Guid.NewGuid();

        // Varsayılan gün başlangıcı 06:00 - 01:00 bu eşiğin ÖNCESİNDE.
        var openedAt = new DateTime(2026, 8, 23, 1, 0, 0, DateTimeKind.Utc);
        var expectedBusinessDate = openedAt.AddDays(-1).Date;

        await CreateClosedOrderAsync(branch.Id, variant.Id, userId, quantity: 1, openedAt);

        await WithUnitOfWorkAsync(async () =>
        {
            var facts = await _orderReportAppService.GetHourlyDensityFactsAsync(branch.Id, openedAt.AddDays(-2), openedAt.AddDays(2));

            var fact = facts.Orders.ShouldHaveSingleItem();
            fact.Hour.ShouldBe(1); // ham açılış saati - kaymaz.
            fact.DayOfWeek.ShouldBe((int)expectedBusinessDate.DayOfWeek); // iş günü bir önceki güne kayar.
        });
    }

    /// <summary>bkz. HourlyDensityFactsDto sınıf üstü açıklaması - TÜM satırları İptal olan bir sipariş bile "adisyon sayısı"ndan (talebin ne zaman geldiği) düşmemeli.</summary>
    [Fact]
    public async Task GetHourlyDensityFactsAsync_Should_Count_Order_Even_When_All_Lines_Are_Voided()
    {
        var branch = await CreateBranchAsync("DENS-2");
        _currentOu.Change(branch.Id);
        var variant = await CreateSellableProductAsync(branch.Id, price: 50m);
        var userId = Guid.NewGuid();
        var openedAt = new DateTime(2026, 8, 23, 12, 0, 0, DateTimeKind.Utc);
        var orderId = Guid.Empty;

        await WithUnitOfWorkAsync(async () =>
        {
            using (SetCurrentUser(userId))
            {
                var order = await _orderAppService.CreateAsync(new CreateOrderDto { ServiceType = (int)ServiceType.Takeaway, SalesChannel = (int)SalesChannel.InStore });
                order = await _orderAppService.AddLineAsync(order.Id, new AddOrderLineDto { ProductVariantId = variant.Id, Quantity = 1 });
                order = await _orderAppService.VoidLineAsync(order.Id, order.Lines.Single().Id);
                // TotalAmount artık 0 (İptal), fulfillment tamam (İptal terminal) - ödemesiz kapatılabilir.
                order = await _orderAppService.CloseAsync(order.Id);
                orderId = order.Id;
            }
        });

        await WithUnitOfWorkAsync(async () =>
        {
            var entity = await _orderRepository.GetAsync(orderId);
            typeof(OrderEntity).GetProperty(nameof(OrderEntity.CreationTime))!.SetValue(entity, openedAt);
            await _orderRepository.UpdateAsync(entity, autoSave: true);
        });

        await WithUnitOfWorkAsync(async () =>
        {
            var facts = await _orderReportAppService.GetHourlyDensityFactsAsync(branch.Id, openedAt.AddHours(-1), openedAt.AddHours(1));

            facts.Orders.ShouldHaveSingleItem();
    facts.Orders.Single().NetRevenueExcludingVat.ShouldBe(0m);
            facts.Lines.ShouldBeEmpty(); // İptal satır departman kırılımına GİRMEMELİ.
        });
    }

    /// <summary>
    /// bkz. REST-223 - garson performansı: adisyon sayısı/ciro/ortalama, İkram/İptal/İndirim
    /// ORANLARI (mutlak sayı değil) ve bahşişin FARKLI bir kimliğe (Payment.ReceivedByUserId)
    /// bağlanabildiği (adisyonu açan StaffA, ödemeyi StaffB tahsil ediyor) senaryosu.
    /// </summary>
    [Fact]
    public async Task GetStaffPerformanceReportAsync_Should_Compute_Ratios_And_Attribute_Tip_To_Collecting_Staff()
    {
        var branch = await CreateBranchAsync("PERF-1");
        _currentOu.Change(branch.Id);
        var variant = await CreateSellableProductAsync(branch.Id, price: 100m);
        var staffA = Guid.NewGuid();
        var staffB = Guid.NewGuid();
        var creationTime = new DateTime(2026, 8, 23, 12, 0, 0, DateTimeKind.Utc);
        var orderIds = new List<Guid>();

        await WithUnitOfWorkAsync(async () =>
        {
            using (SetCurrentUser(staffA))
            {
                // Order1: StaffA açar, normal teslim, ödemeyi de StaffA tahsil eder (bahşişsiz).
                var order1 = await _orderAppService.CreateAsync(new CreateOrderDto { ServiceType = (int)ServiceType.Takeaway, SalesChannel = (int)SalesChannel.InStore });
                order1 = await _orderAppService.AddLineAsync(order1.Id, new AddOrderLineDto { ProductVariantId = variant.Id, Quantity = 1 });
                order1 = await _orderAppService.DeliverLinesDirectlyAsync(order1.Id, new OrderLineIdsDto { LineIds = order1.Lines.Select(l => l.Id).ToList() });
                order1 = await _orderAppService.AddPaymentAsync(order1.Id, new AddPaymentDto { PaymentType = PaymentType.Card, Amount = order1.TotalAmount, Tip = 0m });
                order1 = await _orderAppService.CloseAsync(order1.Id);
                orderIds.Add(order1.Id);

                // Order2: StaffA açar, satırı İKRAM eder (TotalAmount 0'a düşer) - bkz. Order.Close,
                // 0 ödemeyle (Payment.Amount pozitif olmak ZORUNDA, hiç ödeme eklenmez) kapanabilir.
                var order2 = await _orderAppService.CreateAsync(new CreateOrderDto { ServiceType = (int)ServiceType.Takeaway, SalesChannel = (int)SalesChannel.InStore });
                order2 = await _orderAppService.AddLineAsync(order2.Id, new AddOrderLineDto { ProductVariantId = variant.Id, Quantity = 1 });
                order2 = await _orderAppService.DeliverLinesDirectlyAsync(order2.Id, new OrderLineIdsDto { LineIds = order2.Lines.Select(l => l.Id).ToList() });
                order2 = await _orderAppService.CompLineAsync(order2.Id, order2.Lines.Single().Id);
                order2 = await _orderAppService.CloseAsync(order2.Id);
                orderIds.Add(order2.Id);

                // Order3: StaffA açar, normal teslim, ödemeyi (100 tutar, 8 bahşiş) StaffB tahsil eder.
                var order3 = await _orderAppService.CreateAsync(new CreateOrderDto { ServiceType = (int)ServiceType.Takeaway, SalesChannel = (int)SalesChannel.InStore });
                order3 = await _orderAppService.AddLineAsync(order3.Id, new AddOrderLineDto { ProductVariantId = variant.Id, Quantity = 1 });
                order3 = await _orderAppService.DeliverLinesDirectlyAsync(order3.Id, new OrderLineIdsDto { LineIds = order3.Lines.Select(l => l.Id).ToList() });

                using (SetCurrentUser(staffB))
                {
                    order3 = await _orderAppService.AddPaymentAsync(order3.Id, new AddPaymentDto { PaymentType = PaymentType.Cash, Amount = order3.TotalAmount, Tip = 8m });
                }

                order3 = await _orderAppService.CloseAsync(order3.Id);
                orderIds.Add(order3.Id);
            }
        });

        await WithUnitOfWorkAsync(async () =>
        {
            foreach (var id in orderIds)
            {
                var entity = await _orderRepository.GetAsync(id);
                typeof(OrderEntity).GetProperty(nameof(OrderEntity.CreationTime))!.SetValue(entity, creationTime);
                await _orderRepository.UpdateAsync(entity, autoSave: true);
            }
        });

        await WithUnitOfWorkAsync(async () =>
        {
            var report = await _orderReportAppService.GetStaffPerformanceReportAsync(new GetStaffPerformanceReportInput
            {
                OrganizationUnitId = branch.Id,
                FromBusinessDate = new DateOnly(2026, 8, 23),
                ToBusinessDate = new DateOnly(2026, 8, 23)
            });

            report.StaffIdentityNote.ShouldContain("CreatorId");

            var staffAItem = report.ByStaff.Single(s => s.StaffUserId == staffA);
            staffAItem.OrderCount.ShouldBe(3); // ÜÇ adisyonu da StaffA AÇTI.
            // bkz. ProductSettings.DefaultTaxRatePercentage - varsayılan %10 KDV: KDV hariç net
            // 90.91+0+90.91=181.82 (Order2'nin İkram satırı zaten 0'dır).
            staffAItem.TotalRevenue.ShouldBe(181.82m);
            staffAItem.AverageOrderAmount.ShouldBe(60.61m); // 181.82 / 3
            staffAItem.CompRatio.ShouldBe(33.33m); // 3 adisyonun 1'inde İkram var.
            staffAItem.VoidedRatio.ShouldBe(0m);
            staffAItem.TipAmount.ShouldBe(0m); // StaffA HİÇ ödeme tahsil ETMEDİ.
            staffAItem.CollectedPaymentAmount.ShouldBe(100m); // yalnızca Order1'i StaffA tahsil etti.

            var staffBItem = report.ByStaff.Single(s => s.StaffUserId == staffB);
            staffBItem.OrderCount.ShouldBe(0); // StaffB HİÇ adisyon AÇMADI - yine de rapordadır (birleşim).
            staffBItem.TipAmount.ShouldBe(8m); // bkz. Payment.ReceivedByUserId - REST-227 İLE AYNI kimlik.
            staffBItem.CollectedPaymentAmount.ShouldBe(100m); // Order3'ün tutarını StaffB tahsil etti.
            staffBItem.TipToCollectedPaymentRatioPercent.ShouldBe(8m); // 8/100*100

            report.ByHour.Sum(h => h.OrderCount).ShouldBe(3);
        });
    }

    [Fact]
    public async Task GetStaffPerformanceReportAsync_Should_Filter_By_CashSessionId()
    {
        var branch = await CreateBranchAsync("PERF-2");
        _currentOu.Change(branch.Id);
        var variant = await CreateSellableProductAsync(branch.Id, price: 40m);
        var staffA = Guid.NewGuid();
        var staffC = Guid.NewGuid();
        var creationTime = new DateTime(2026, 8, 23, 12, 0, 0, DateTimeKind.Utc);
        var orderIds = new List<Guid>();

        await WithUnitOfWorkAsync(async () =>
        {
            // Order1: varsayılan (açık) kasa oturumuyla ödenir - bkz. FakeCashSessionGuard.DefaultSessionId.
            using (SetCurrentUser(staffA))
            {
                var order1 = await _orderAppService.CreateAsync(new CreateOrderDto { ServiceType = (int)ServiceType.Takeaway, SalesChannel = (int)SalesChannel.InStore });
                order1 = await _orderAppService.AddLineAsync(order1.Id, new AddOrderLineDto { ProductVariantId = variant.Id, Quantity = 1 });
                order1 = await _orderAppService.DeliverLinesDirectlyAsync(order1.Id, new OrderLineIdsDto { LineIds = order1.Lines.Select(l => l.Id).ToList() });
                order1 = await _orderAppService.AddPaymentAsync(order1.Id, new AddPaymentDto { PaymentType = PaymentType.Card, Amount = order1.TotalAmount, Tip = 0m });
                order1 = await _orderAppService.CloseAsync(order1.Id);
                orderIds.Add(order1.Id);
            }

            // Order2: StaffC'nin kasa oturumu YOK (bkz. FakeCashSessionGuard.SetNoSession) - Kart
            // ödemesi yine de geçer ama CashSessionId damgalanmaz (null kalır).
            _fakeCashSessionGuard.SetNoSession(staffC);
            using (SetCurrentUser(staffC))
            {
                var order2 = await _orderAppService.CreateAsync(new CreateOrderDto { ServiceType = (int)ServiceType.Takeaway, SalesChannel = (int)SalesChannel.InStore });
                order2 = await _orderAppService.AddLineAsync(order2.Id, new AddOrderLineDto { ProductVariantId = variant.Id, Quantity = 1 });
                order2 = await _orderAppService.DeliverLinesDirectlyAsync(order2.Id, new OrderLineIdsDto { LineIds = order2.Lines.Select(l => l.Id).ToList() });
                order2 = await _orderAppService.AddPaymentAsync(order2.Id, new AddPaymentDto { PaymentType = PaymentType.Card, Amount = order2.TotalAmount, Tip = 0m });
                order2 = await _orderAppService.CloseAsync(order2.Id);
                orderIds.Add(order2.Id);
            }
        });

        await WithUnitOfWorkAsync(async () =>
        {
            foreach (var id in orderIds)
            {
                var entity = await _orderRepository.GetAsync(id);
                typeof(OrderEntity).GetProperty(nameof(OrderEntity.CreationTime))!.SetValue(entity, creationTime);
                await _orderRepository.UpdateAsync(entity, autoSave: true);
            }
        });

        await WithUnitOfWorkAsync(async () =>
        {
            var report = await _orderReportAppService.GetStaffPerformanceReportAsync(new GetStaffPerformanceReportInput
            {
                OrganizationUnitId = branch.Id,
                FromBusinessDate = new DateOnly(2026, 8, 23),
                ToBusinessDate = new DateOnly(2026, 8, 23),
                CashSessionId = FakeCashSessionGuard.DefaultSessionId
            });

            report.ByStaff.ShouldHaveSingleItem().StaffUserId.ShouldBe(staffA);
        });
    }

    [Fact]
    public async Task ExportStaffPerformanceReportAsync_Should_Return_Csv_With_Section_Headers()
    {
        var branch = await CreateBranchAsync("PERF-CSV");
        _currentOu.Change(branch.Id);
        var variant = await CreateSellableProductAsync(branch.Id, price: 30m);
        var userId = Guid.NewGuid();
        var creationTime = new DateTime(2026, 8, 23, 12, 0, 0, DateTimeKind.Utc);

        await CreateClosedOrderAsync(branch.Id, variant.Id, userId, quantity: 1, creationTime);

        await WithUnitOfWorkAsync(async () =>
        {
            var csvBytes = await _orderReportAppService.ExportStaffPerformanceReportAsync(new GetStaffPerformanceReportInput
            {
                OrganizationUnitId = branch.Id,
                FromBusinessDate = new DateOnly(2026, 8, 23),
                ToBusinessDate = new DateOnly(2026, 8, 23)
            });

            var csv = Encoding.UTF8.GetString(csvBytes);
            csv.ShouldContain("== NOT ==");
            csv.ShouldContain("== PERSONEL ==");
            csv.ShouldContain("== SAAT DILIMI ==");
        });
    }

    /// <summary>
    /// bkz. REST-229 - mutfak hazırlık süresi ham verisi: normal akış (Fire -> Ready -> Deliver)
    /// FiredAt/ReadyAt/DeliveredAt'ın ÜÇÜNÜ DE damgalar; PrepMinutes/ServiceDelayMinutes/
    /// TotalMinutes bu üç damgadan hesaplanır. CreationTime İLE AYNI reflection tekniği (AppService
    /// üzerinden erişilemeyen alanlar) burada FiredAt/ReadyAt/DeliveredAt için kullanılıyor.
    /// </summary>
    [Fact]
    public async Task GetKitchenPerformanceFactsAsync_Should_Compute_Durations_For_Fully_Timestamped_Line()
    {
        var branch = await CreateBranchAsync("KITCHEN-1");
        _currentOu.Change(branch.Id);
        var variant = await CreateSellableProductAsync(branch.Id, price: 40m);
        var userId = Guid.NewGuid();
        var firedAt = new DateTime(2026, 8, 23, 12, 0, 0, DateTimeKind.Utc);
        var readyAt = firedAt.AddMinutes(5);
        var deliveredAt = firedAt.AddMinutes(9);
        var orderId = Guid.Empty;
        var lineId = 0;

        await WithUnitOfWorkAsync(async () =>
        {
            using (SetCurrentUser(userId))
            {
                var order = await _orderAppService.CreateAsync(new CreateOrderDto { ServiceType = (int)ServiceType.Takeaway, SalesChannel = (int)SalesChannel.InStore });
                order = await _orderAppService.AddLineAsync(order.Id, new AddOrderLineDto { ProductVariantId = variant.Id, Quantity = 1 });
                lineId = order.Lines.Single().Id;
                order = await _orderAppService.FireLinesAsync(order.Id, new OrderLineIdsDto { LineIds = new List<int> { lineId } });
                order = await _orderAppService.MarkLinesReadyAsync(order.Id, new OrderLineIdsDto { LineIds = new List<int> { lineId } });
                order = await _orderAppService.MarkLinesDeliveredAsync(order.Id, new OrderLineIdsDto { LineIds = new List<int> { lineId } });
                orderId = order.Id;
            }
        });

        await WithUnitOfWorkAsync(async () =>
        {
            var entity = await _orderRepository.GetAsync(orderId);
            var line = entity.Lines.Single(l => l.Id == lineId);
            typeof(OrderLine).GetProperty(nameof(OrderLine.FiredAt))!.SetValue(line, firedAt);
            typeof(OrderLine).GetProperty(nameof(OrderLine.ReadyAt))!.SetValue(line, readyAt);
            typeof(OrderLine).GetProperty(nameof(OrderLine.DeliveredAt))!.SetValue(line, deliveredAt);
            typeof(OrderEntity).GetProperty(nameof(OrderEntity.CreationTime))!.SetValue(entity, firedAt);
            await _orderRepository.UpdateAsync(entity, autoSave: true);
        });

        await WithUnitOfWorkAsync(async () =>
        {
            var facts = await _orderReportAppService.GetKitchenPerformanceFactsAsync(branch.Id, firedAt.AddHours(-1), firedAt.AddHours(1));

            var fact = facts.Lines.ShouldHaveSingleItem();
            fact.Hour.ShouldBe(12);
            fact.PrepMinutes.ShouldBe(5m);
            fact.ServiceDelayMinutes.ShouldBe(4m);
            fact.TotalMinutes.ShouldBe(9m);
        });
    }

    /// <summary>bkz. OrderLine.ReadyAt sınıf üstü açıklaması - DeliverLinesDirectlyAsync (mutfak atlanan yol) ReadyAt'i HİÇ doldurmaz, bu yüzden satır rapordan dışlanır.</summary>
    [Fact]
    public async Task GetKitchenPerformanceFactsAsync_Should_Exclude_Directly_Delivered_Lines()
    {
        var branch = await CreateBranchAsync("KITCHEN-2");
        _currentOu.Change(branch.Id);
        var variant = await CreateSellableProductAsync(branch.Id, price: 40m);
        var userId = Guid.NewGuid();
        var deliveredAt = new DateTime(2026, 8, 23, 12, 0, 0, DateTimeKind.Utc);
        var orderId = Guid.Empty;

        await WithUnitOfWorkAsync(async () =>
        {
            using (SetCurrentUser(userId))
            {
                var order = await _orderAppService.CreateAsync(new CreateOrderDto { ServiceType = (int)ServiceType.Takeaway, SalesChannel = (int)SalesChannel.InStore });
                order = await _orderAppService.AddLineAsync(order.Id, new AddOrderLineDto { ProductVariantId = variant.Id, Quantity = 1 });
                order = await _orderAppService.DeliverLinesDirectlyAsync(order.Id, new OrderLineIdsDto { LineIds = order.Lines.Select(l => l.Id).ToList() });
                orderId = order.Id;
            }
        });

        await WithUnitOfWorkAsync(async () =>
        {
            var entity = await _orderRepository.GetAsync(orderId);
            var line = entity.Lines.Single();
            typeof(OrderLine).GetProperty(nameof(OrderLine.FiredAt))!.SetValue(line, deliveredAt);
            typeof(OrderLine).GetProperty(nameof(OrderLine.DeliveredAt))!.SetValue(line, deliveredAt);
            typeof(OrderEntity).GetProperty(nameof(OrderEntity.CreationTime))!.SetValue(entity, deliveredAt);
            await _orderRepository.UpdateAsync(entity, autoSave: true);
        });

        await WithUnitOfWorkAsync(async () =>
        {
            var facts = await _orderReportAppService.GetKitchenPerformanceFactsAsync(branch.Id, deliveredAt.AddHours(-1), deliveredAt.AddHours(1));

            facts.Lines.ShouldBeEmpty();
        });
    }

    /// <summary>bkz. Jira kuralı "damgalar eklenmeden önceki satırlarda süre hesaplanamaz; rapor o dönem için boş döner, tahmin üretilmez" - geçmiş (REST-229 öncesi) bir Teslim satırını simüle eder.</summary>
    [Fact]
    public async Task GetKitchenPerformanceFactsAsync_Should_Exclude_Historical_Lines_Without_Timestamps()
    {
        var branch = await CreateBranchAsync("KITCHEN-3");
        _currentOu.Change(branch.Id);
        var variant = await CreateSellableProductAsync(branch.Id, price: 40m);
        var userId = Guid.NewGuid();
        var referenceTime = new DateTime(2026, 8, 23, 12, 0, 0, DateTimeKind.Utc);
        var orderId = Guid.Empty;
        var lineId = 0;

        await WithUnitOfWorkAsync(async () =>
        {
            using (SetCurrentUser(userId))
            {
                var order = await _orderAppService.CreateAsync(new CreateOrderDto { ServiceType = (int)ServiceType.Takeaway, SalesChannel = (int)SalesChannel.InStore });
                order = await _orderAppService.AddLineAsync(order.Id, new AddOrderLineDto { ProductVariantId = variant.Id, Quantity = 1 });
                lineId = order.Lines.Single().Id;
                order = await _orderAppService.FireLinesAsync(order.Id, new OrderLineIdsDto { LineIds = new List<int> { lineId } });
                order = await _orderAppService.MarkLinesReadyAsync(order.Id, new OrderLineIdsDto { LineIds = new List<int> { lineId } });
                order = await _orderAppService.MarkLinesDeliveredAsync(order.Id, new OrderLineIdsDto { LineIds = new List<int> { lineId } });
                orderId = order.Id;
            }
        });

        // Migrasyon ÖNCESİ oluşmuş bir satırı simüle eder: FiredAt VAR (eski alan) ama ReadyAt/DeliveredAt HİÇ doldurulmamış.
        await WithUnitOfWorkAsync(async () =>
        {
            var entity = await _orderRepository.GetAsync(orderId);
            var line = entity.Lines.Single(l => l.Id == lineId);
            typeof(OrderLine).GetProperty(nameof(OrderLine.FiredAt))!.SetValue(line, referenceTime);
            typeof(OrderLine).GetProperty(nameof(OrderLine.ReadyAt))!.SetValue(line, null);
            typeof(OrderLine).GetProperty(nameof(OrderLine.DeliveredAt))!.SetValue(line, null);
            typeof(OrderEntity).GetProperty(nameof(OrderEntity.CreationTime))!.SetValue(entity, referenceTime);
            await _orderRepository.UpdateAsync(entity, autoSave: true);
        });

        await WithUnitOfWorkAsync(async () =>
        {
            var facts = await _orderReportAppService.GetKitchenPerformanceFactsAsync(branch.Id, referenceTime.AddHours(-1), referenceTime.AddHours(1));

            facts.Lines.ShouldBeEmpty();
        });
    }
}
