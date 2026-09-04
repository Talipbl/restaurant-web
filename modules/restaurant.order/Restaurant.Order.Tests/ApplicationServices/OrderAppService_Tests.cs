using System;
using System.Linq;
using System.Security.Claims;
using System.Threading.Tasks;
using Restaurant.Order.Dtos;
using Restaurant.Order.Entities;
using Restaurant.Order.Services;
using Restaurant.Products.Entities;
using Restaurant.Products.Enums;
using Restaurant.Shared.Data;
using Restaurant.Shared.Enums;
using Restaurant.Shared.Organizations;
using Shouldly;
using Volo.Abp;
using Volo.Abp.Domain.Repositories;
using Volo.Abp.Guids;
using Volo.Abp.Identity;
using Volo.Abp.Security.Claims;
using Volo.Abp.Users;
using Xunit;
using OrderEntity = Restaurant.Order.Entities.Order;

namespace Restaurant.Order.Tests.ApplicationServices;

/// <summary>
/// OrderAppService.CreateAsync'in ServiceType/TableId parametrelerini (REST-105) ve
/// GetListAsync'in ServiceType filtresini doğrular.
/// </summary>
public class OrderAppService_Tests : OrderIntegrationTestBase
{
    private readonly IOrderAppService _orderAppService;
    private readonly IOrderReportAppService _orderReportAppService;
    private readonly IRepository<OrganizationUnit, Guid> _organizationUnitRepository;
    private readonly IRepository<Table, Guid> _tableRepository;
    private readonly IRepository<Product, Guid> _productRepository;
    private readonly IRepository<ProductVariant, Guid> _productVariantRepository;
    private readonly IRepository<ProductOrganizationUnit, Guid> _productOrganizationUnitRepository;
    private readonly IRepository<Campaign, Guid> _campaignRepository;
    private readonly IRepository<OrderEntity, Guid> _orderRepository;
    private readonly ICurrentOrganizationUnit _currentOu;
    private readonly BranchOperationStateManager _branchOperationStateManager;
    private readonly ICurrentPrincipalAccessor _currentPrincipalAccessor;

    public OrderAppService_Tests()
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
        _branchOperationStateManager = GetRequiredService<BranchOperationStateManager>();
        _currentPrincipalAccessor = GetRequiredService<ICurrentPrincipalAccessor>();
    }

    /// <summary>
    /// bkz. REST-216/217 - AddPaymentAsync artık CurrentUser.GetId() ile ödemeyi alan kullanıcıyı
    /// damgalıyor; StockCountAppService_Tests.SetCurrentUser ile AYNI desen.
    /// </summary>
    private IDisposable SetCurrentUser(Guid userId)
    {
        var identity = new ClaimsIdentity();
        identity.AddClaim(new Claim(AbpClaimTypes.UserId, userId.ToString()));
        return _currentPrincipalAccessor.Change(new ClaimsPrincipal(identity));
    }

    private async Task<OrganizationUnit> CreateBranchAsync(string code = "00001")
    {
        var branch = new OrganizationUnit(Guid.NewGuid(), "Test Branch");
        typeof(OrganizationUnit).GetProperty(nameof(OrganizationUnit.Code))!.SetValue(branch, code);
        return await _organizationUnitRepository.InsertAsync(branch, autoSave: true);
    }

    /// <summary>bkz. REST-203 - Product artık fiyatsız şemsiye kayıt; satılabilmesi için branch'te ProductOrganizationUnit.IsAvailableForSale=true gerekir (bkz. OrderAppService.EnsureProductAvailableForSaleAsync).</summary>
    private async Task<ProductVariant> CreateSellableProductAsync(Guid organizationUnitId, decimal price, decimal? cost = null)
    {
        var product = new Product(
            Guid.NewGuid(), $"Product-{Guid.NewGuid():N}", $"SKU-{Guid.NewGuid():N}".Substring(0, 15), Guid.NewGuid());
        await _productRepository.InsertAsync(product, autoSave: true);

        var variant = new ProductVariant(
            Guid.NewGuid(), product.Id, name: null, code: $"VAR-{Guid.NewGuid():N}".Substring(0, 15),
            price: price, unit: "adet", currency: "TRY", isDefault: true);
        await _productVariantRepository.InsertAsync(variant, autoSave: true);

        var link = new ProductOrganizationUnit(Guid.NewGuid(), variant.Id, organizationUnitId);
        link.Enable();
        if (cost.HasValue)
        {
            link.UpdateCost(cost.Value, "TRY", Guid.NewGuid(), 1);
        }
        await _productOrganizationUnitRepository.InsertAsync(link, autoSave: true);

        return variant;
    }

    [Fact]
    public async Task CreateAsync_Should_Create_Takeaway_Order_Without_Table()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var branch = await CreateBranchAsync();
            _currentOu.Change(branch.Id);

            var dto = await _orderAppService.CreateAsync(new CreateOrderDto
            {
                ServiceType = (int)ServiceType.Takeaway,
                SalesChannel = (int)SalesChannel.InStore
            });

            dto.ServiceType.ShouldBe((int)ServiceType.Takeaway);
            dto.TableId.ShouldBeNull();
            dto.OrganizationUnitId.ShouldBe(branch.Id);
        });
    }

    [Fact]
    public async Task CreateAsync_Should_Create_DineIn_Order_And_Occupy_Table()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var branch = await CreateBranchAsync();
            _currentOu.Change(branch.Id);

            var table = new Table(Guid.NewGuid(), branch.Id, "T1");
            await _tableRepository.InsertAsync(table, autoSave: true);

            var dto = await _orderAppService.CreateAsync(new CreateOrderDto
            {
                ServiceType = (int)ServiceType.DineIn,
                TableId = table.Id,
                SalesChannel = (int)SalesChannel.InStore
            });

            dto.ServiceType.ShouldBe((int)ServiceType.DineIn);
            dto.TableId.ShouldBe(table.Id);

            var reloadedTable = await _tableRepository.GetAsync(table.Id);
            reloadedTable.IsOccupied.ShouldBeTrue();
        });
    }

    [Fact]
    public async Task CreateAsync_Should_Throw_When_DineIn_Without_TableId()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var branch = await CreateBranchAsync();
            _currentOu.Change(branch.Id);

            var exception = await Record.ExceptionAsync(() => _orderAppService.CreateAsync(new CreateOrderDto
            {
                ServiceType = (int)ServiceType.DineIn,
                SalesChannel = (int)SalesChannel.InStore
            }));

            exception.ShouldNotBeNull();
            exception.ShouldBeOfType<BusinessException>();
            ((BusinessException)exception).Code.ShouldBe(OrderErrorCodes.TableRequiredForDineIn);
        });
    }

    [Fact]
    public async Task GetListAsync_Should_Filter_By_ServiceType()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var branch = await CreateBranchAsync();
            _currentOu.Change(branch.Id);

            var table = new Table(Guid.NewGuid(), branch.Id, "T1");
            await _tableRepository.InsertAsync(table, autoSave: true);

            await _orderAppService.CreateAsync(new CreateOrderDto { ServiceType = (int)ServiceType.Takeaway, SalesChannel = (int)SalesChannel.InStore });
            await _orderAppService.CreateAsync(new CreateOrderDto { ServiceType = (int)ServiceType.DineIn, TableId = table.Id, SalesChannel = (int)SalesChannel.InStore });

            var result = await _orderAppService.GetListAsync(new GetOrderListDto
            {
                ServiceType = (int)ServiceType.DineIn
            });

            result.TotalCount.ShouldBe(1L);
            result.Items.Single().ServiceType.ShouldBe((int)ServiceType.DineIn);
        });
    }

    [Fact]
    public async Task GetListAsync_Should_Include_Product_Display_Details_On_Lines()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var branch = await CreateBranchAsync();
            _currentOu.Change(branch.Id);
            var variant = await CreateSellableProductAsync(branch.Id, price: 100m);
            variant.SetStockMode(ProductStockMode.Composite, null, null, null);
            await _productVariantRepository.UpdateAsync(variant, autoSave: true);

            var order = await _orderAppService.CreateAsync(new CreateOrderDto
            {
                ServiceType = (int)ServiceType.Takeaway,
                SalesChannel = (int)SalesChannel.InStore
            });
            await _orderAppService.AddLineAsync(order.Id, new AddOrderLineDto
            {
                ProductVariantId = variant.Id,
                Quantity = 1
            });

            var line = (await _orderAppService.GetListAsync(new GetOrderListDto())).Items.Single().Lines.Single();
            var product = await _productRepository.GetAsync(variant.ProductId);

            line.ProductName.ShouldBe(product.Name);
            line.ProductVariantName.ShouldBe(product.Name);
            line.StockMode.ShouldBe((int)ProductStockMode.Composite);
        });
    }

    #region Kampanya İndirimleri - Otomatik Orkestrasyon (REST-185)

    /// <summary>
    /// bkz. REST-185 kullanıcı kararı - kampanya indirimleri OTOMATİK uygulanır: kasiyer/istemci
    /// tarafında REST-204'ün manuel POST {id}/discount'u gibi AYRI bir çağrı GEREKMEZ.
    /// OrderManager.RecalculateCampaignDiscountsAsync'in AddLineAsync'ten HEMEN SONRA
    /// OrderAppService orkestrasyonunda çağrıldığını uçtan uca (gerçek AppService.AddLineAsync
    /// üzerinden) doğrular - OrderManager_Tests.cs'teki testler bu metodu DOĞRUDAN çağırıyordu,
    /// burası GERÇEK orkestrasyon telinin çalıştığını kanıtlıyor.
    /// </summary>
    [Fact]
    public async Task AddLineAsync_Should_Automatically_Apply_Active_Campaign_Discount_Without_A_Separate_Call()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var branch = await CreateBranchAsync();
            _currentOu.Change(branch.Id);
            var variant = await CreateSellableProductAsync(branch.Id, price: 100m);

            var campaign = new Campaign(Guid.NewGuid(), "Otomatik Kampanya", $"CAMP-AUTO-{Guid.NewGuid():N}".Substring(0, 15), CampaignDiscountType.Percentage, 15m);
            campaign.SetProductVariants(new[] { variant.Id }, SimpleGuidGenerator.Instance);
            await _campaignRepository.InsertAsync(campaign, autoSave: true);

            var order = await _orderAppService.CreateAsync(new CreateOrderDto
            {
                ServiceType = (int)ServiceType.Takeaway,
                SalesChannel = (int)SalesChannel.InStore
            });

            var updated = await _orderAppService.AddLineAsync(order.Id, new AddOrderLineDto
            {
                ProductVariantId = variant.Id,
                Quantity = 1
            });

            var line = updated.Lines.Single();
            line.DiscountAmount.ShouldBe(15m); // 100 * %15, hiçbir manuel indirim çağrısı yapılmadı
            line.CampaignId.ShouldBe(campaign.Id);
        });
    }

    #endregion

    #region İndirim / Marj Raporu (REST-185)

    [Fact]
    public async Task GetDiscountMarginReportAsync_Should_Compute_Gross_Discount_Cost_And_Margin_Correctly()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var branch = await CreateBranchAsync();
            _currentOu.Change(branch.Id);
            // Fiyat 100, maliyet 40, KDV oranı varsayılan ayar (%10 - bkz. ProductSettingDefinitionProvider).
            var variant = await CreateSellableProductAsync(branch.Id, price: 100m, cost: 40m);

            var campaign = new Campaign(Guid.NewGuid(), "Rapor Kampanyası", $"CAMP-REPORT-{Guid.NewGuid():N}".Substring(0, 15), CampaignDiscountType.Percentage, 10m);
            campaign.SetProductVariants(new[] { variant.Id }, SimpleGuidGenerator.Instance);
            await _campaignRepository.InsertAsync(campaign, autoSave: true);

            var order = await _orderAppService.CreateAsync(new CreateOrderDto
            {
                ServiceType = (int)ServiceType.Takeaway,
                SalesChannel = (int)SalesChannel.InStore
            });
            await _orderAppService.AddLineAsync(order.Id, new AddOrderLineDto { ProductVariantId = variant.Id, Quantity = 1 });

            var fromDate = DateTime.Now.Date;
            var toDate = DateTime.Now.Date;
            var report = await _orderReportAppService.GetDiscountMarginReportAsync(fromDate, toDate, branch.Id);

            // Brüt (indirim öncesi, KDV dahil): 100. İndirim: %10 => 10. Net (indirim sonrası, KDV dahil): 90.
            report.GrossRevenue.ShouldBe(100m);
            report.TotalDiscountAmount.ShouldBe(10m);
            report.NetRevenueAfterDiscount.ShouldBe(90m);
            report.TotalCost.ShouldBe(40m);

            // KDV oranı %10 (varsayılan ayar) - brüt tutarın İÇİNDEKİ pay: 100*10/110 = 9.09; net: 90*10/110 = 8.18.
            var expectedGrossExcludingTax = Math.Round(100m - (100m * 10m / 110m), 2, MidpointRounding.AwayFromZero);
            var expectedNetExcludingTax = Math.Round(90m - (90m * 10m / 110m), 2, MidpointRounding.AwayFromZero);

            report.NetRevenueExcludingTax.ShouldBe(expectedNetExcludingTax);
            report.MarginBeforeDiscount.ShouldBe(expectedGrossExcludingTax - 40m);
            report.MarginAfterDiscount.ShouldBe(expectedNetExcludingTax - 40m);
            report.OrderCount.ShouldBe(1);
            report.LineCount.ShouldBe(1);
        });
    }

    #endregion

    #region Şube dondurulduğunda POS satışının engellenmesi (REST-210)

    [Fact]
    public async Task CreateAsync_Should_Throw_When_Branch_Is_Frozen()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var branch = await CreateBranchAsync();
            _currentOu.Change(branch.Id);

            await _branchOperationStateManager.FreezeAsync(
                branch.Id, BranchFreezeReason.StockCount, referenceId: null, Guid.NewGuid());

            var exception = await Assert.ThrowsAsync<BusinessException>(async () =>
            {
                await _orderAppService.CreateAsync(new CreateOrderDto
                {
                    ServiceType = (int)ServiceType.Takeaway,
                    SalesChannel = (int)SalesChannel.InStore
                });
            });

            exception.Code.ShouldBe("Shared:BranchOperation:StockFrozen");
        });
    }

    /// <summary>
    /// bkz. REST-210 kabul kriteri - donmuş şubede sipariş açma reddedilir AMA dondurulmadan ÖNCE
    /// açılmış bir siparişte ödeme alma ve adisyon kapatma engellenmez (stoğa dokunmuyorlar).
    /// </summary>
    [Fact]
    public async Task AddPaymentAsync_And_CloseAsync_Should_Succeed_When_Branch_Is_Frozen()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var branch = await CreateBranchAsync();
            _currentOu.Change(branch.Id);
            var variant = await CreateSellableProductAsync(branch.Id, price: 100m);

            var order = await _orderAppService.CreateAsync(new CreateOrderDto
            {
                ServiceType = (int)ServiceType.Takeaway,
                SalesChannel = (int)SalesChannel.InStore
            });

            var withLine = await _orderAppService.AddLineAsync(order.Id, new AddOrderLineDto
            {
                ProductVariantId = variant.Id,
                Quantity = 1
            });
            var lineId = withLine.Lines.Single().Id;

            // Fulfillment donmadan ÖNCE tamamlanır (Close() bunu şart koşuyor; Fire zaten guard'a
            // tabi - bu test onu değil, Payment/Close'un ETKİLENMEDİĞİNİ doğruluyor).
            await _orderAppService.FireLinesAsync(order.Id, new OrderLineIdsDto { LineIds = { lineId } });
            await _orderAppService.MarkLinesReadyAsync(order.Id, new OrderLineIdsDto { LineIds = { lineId } });
            await _orderAppService.MarkLinesDeliveredAsync(order.Id, new OrderLineIdsDto { LineIds = { lineId } });

            await _branchOperationStateManager.FreezeAsync(
                branch.Id, BranchFreezeReason.StockCount, referenceId: null, Guid.NewGuid());

            OrderDto paid;
            using (SetCurrentUser(Guid.NewGuid()))
            {
                paid = await _orderAppService.AddPaymentAsync(order.Id, new AddPaymentDto
                {
                    PaymentType = PaymentType.Cash,
                    Amount = 100m,
                    Tip = 0m
                });
            }
            paid.Payments.Sum(p => p.Amount).ShouldBe(100m);

            var closed = await _orderAppService.CloseAsync(order.Id);
            closed.Status.ShouldBe((int)OrderStatus.Closed);
        });
    }

    /// <summary>bkz. REST-216/217 kabul kriteri - kasa oturumu açık değilken nakit ödeme alınamıyor.</summary>
    [Fact]
    public async Task AddPaymentAsync_Should_Throw_For_Cash_Payment_When_Cashier_Has_No_Open_Session()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var branch = await CreateBranchAsync();
            _currentOu.Change(branch.Id);
            var variant = await CreateSellableProductAsync(branch.Id, price: 100m);

            var order = await _orderAppService.CreateAsync(new CreateOrderDto
            {
                ServiceType = (int)ServiceType.Takeaway,
                SalesChannel = (int)SalesChannel.InStore
            });

            var cashSessionGuard = (Fakes.FakeCashSessionGuard)GetRequiredService<ICashSessionGuard>();
            var cashierId = Guid.NewGuid();
            cashSessionGuard.SetNoSession(cashierId);

            using (SetCurrentUser(cashierId))
            {
                var exception = await Assert.ThrowsAsync<BusinessException>(async () =>
                {
                    await _orderAppService.AddPaymentAsync(order.Id, new AddPaymentDto
                    {
                        PaymentType = PaymentType.Cash,
                        Amount = 100m,
                        Tip = 0m
                    });
                });

                exception.Code.ShouldBe("Shared:CashSession:NotOpen");
            }
        });
    }

    /// <summary>Kart ödemesi, kasa oturumu olmasa da her zaman kabul edilir (bkz. REST-216 - yalnızca nakit için zorunlu).</summary>
    [Fact]
    public async Task AddPaymentAsync_Should_Allow_Card_Payment_Without_An_Open_Cash_Session()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var branch = await CreateBranchAsync();
            _currentOu.Change(branch.Id);
            var variant = await CreateSellableProductAsync(branch.Id, price: 100m);

            var order = await _orderAppService.CreateAsync(new CreateOrderDto
            {
                ServiceType = (int)ServiceType.Takeaway,
                SalesChannel = (int)SalesChannel.InStore
            });
            await _orderAppService.AddLineAsync(order.Id, new AddOrderLineDto
            {
                ProductVariantId = variant.Id,
                Quantity = 1
            });

            var cashSessionGuard = (Fakes.FakeCashSessionGuard)GetRequiredService<ICashSessionGuard>();
            var cashierId = Guid.NewGuid();
            cashSessionGuard.SetNoSession(cashierId);

            using (SetCurrentUser(cashierId))
            {
                var paid = await _orderAppService.AddPaymentAsync(order.Id, new AddPaymentDto
                {
                    PaymentType = PaymentType.Card,
                    Amount = 100m,
                    Tip = 0m
                });

                paid.Payments.Single().ReceivedByUserId.ShouldBe(cashierId);
                paid.Payments.Single().CashSessionId.ShouldBeNull();
            }
        });
    }

    /// <summary>bkz. REST-216 - açık bir oturum varken alınan nakit ödeme o oturuma damgalanır (POS mutabakatı için).</summary>
    [Fact]
    public async Task AddPaymentAsync_Should_Stamp_CashSessionId_When_Cashier_Has_An_Open_Session()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var branch = await CreateBranchAsync();
            _currentOu.Change(branch.Id);
            var variant = await CreateSellableProductAsync(branch.Id, price: 100m);

            var order = await _orderAppService.CreateAsync(new CreateOrderDto
            {
                ServiceType = (int)ServiceType.Takeaway,
                SalesChannel = (int)SalesChannel.InStore
            });
            await _orderAppService.AddLineAsync(order.Id, new AddOrderLineDto
            {
                ProductVariantId = variant.Id,
                Quantity = 1
            });

            var cashierId = Guid.NewGuid();

            using (SetCurrentUser(cashierId))
            {
                var paid = await _orderAppService.AddPaymentAsync(order.Id, new AddPaymentDto
                {
                    PaymentType = PaymentType.Cash,
                    Amount = 100m,
                    Tip = 0m
                });

                paid.Payments.Single().ReceivedByUserId.ShouldBe(cashierId);
                paid.Payments.Single().CashSessionId.ShouldBe(Fakes.FakeCashSessionGuard.DefaultSessionId);
            }
        });
    }

    [Fact]
    public async Task Cloud_Should_Reject_Payment_For_Branch_Owned_Order_Without_Side_Effect()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var branch = await CreateBranchAsync();
            _currentOu.Change(branch.Id);
            var order = new OrderEntity(Guid.NewGuid(), branch.Id, "00001-20260904-REST295");
            order.AcquireOwnership(branch.Id, DateTime.UtcNow, expectedVersion: 0);
            await _orderRepository.InsertAsync(order, autoSave: true);

            var exception = await Assert.ThrowsAsync<BusinessException>(() =>
                _orderAppService.AddPaymentAsync(order.Id, new AddPaymentDto
                {
                    PaymentType = PaymentType.Card,
                    Amount = 10m
                }));

            exception.Code.ShouldBe(OrderErrorCodes.OrderWriteAuthorityMismatch);
            (await _orderRepository.GetAsync(order.Id)).Payments.ShouldBeEmpty();
        });
    }

    #endregion
}
