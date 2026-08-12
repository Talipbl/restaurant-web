using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Restaurant.Order.Entities;
using Restaurant.Order.Services;
using Restaurant.Products.Entities;
using Restaurant.Shared.Data;
using Shouldly;
using Volo.Abp;
using Volo.Abp.Domain.Repositories;
using Volo.Abp.Identity;
using Xunit;
using OrderEntity = Restaurant.Order.Entities.Order;

namespace Restaurant.Order.Tests.DomainServices;

/// <summary>
/// OrderManager.GenerateOrderNumber'ın numara formatını (OR-yyyyMMdd + 4 haneli rastgele kod)
/// ve satır yaşam döngüsü davranışlarını doğruluyor.
/// </summary>
public class OrderManager_Tests : OrderIntegrationTestBase
{
    private readonly OrderManager _orderManager;
    private readonly IRepository<OrganizationUnit, Guid> _organizationUnitRepository;
    private readonly IRepository<Product, Guid> _productRepository;
    private readonly IRepository<ProductOrganizationUnit, Guid> _productOrganizationUnitRepository;
    private readonly IRepository<Table, Guid> _tableRepository;

    public OrderManager_Tests()
    {
        _orderManager = GetRequiredService<OrderManager>();
        _organizationUnitRepository = GetRequiredService<IRepository<OrganizationUnit, Guid>>();
        _productRepository = GetRequiredService<IRepository<Product, Guid>>();
        _productOrganizationUnitRepository = GetRequiredService<IRepository<ProductOrganizationUnit, Guid>>();
        _tableRepository = GetRequiredService<IRepository<Table, Guid>>();
    }

    private async Task<Table> CreateTableAsync(Guid organizationUnitId, string number = "1")
    {
        var table = new Table(Guid.NewGuid(), organizationUnitId, number);
        return await _tableRepository.InsertAsync(table, autoSave: true);
    }

    private async Task<OrganizationUnit> CreateBranchAsync(string code = "00001")
    {
        var branch = new OrganizationUnit(Guid.NewGuid(), "Test Branch");
        typeof(OrganizationUnit).GetProperty(nameof(OrganizationUnit.Code))!.SetValue(branch, code);
        return await _organizationUnitRepository.InsertAsync(branch, autoSave: true);
    }

    private async Task<Product> CreateProductAsync(decimal price = 50m)
    {
        var product = new Product(
            Guid.NewGuid(),
            $"Product-{Guid.NewGuid():N}",
            $"SKU-{Guid.NewGuid():N}".Substring(0, 15),
            Guid.NewGuid(),
            price,
            "adet",
            "TRY");

        return await _productRepository.InsertAsync(product, autoSave: true);
    }

    private async Task<ProductOrganizationUnit> CreateProductOrganizationUnitAsync(
        Guid productId,
        Guid organizationUnitId,
        decimal? cost = null)
    {
        var link = new ProductOrganizationUnit(Guid.NewGuid(), productId, organizationUnitId);
        if (cost.HasValue)
        {
            link.UpdateCost(cost.Value, "TRY", Guid.NewGuid(), 1);
        }

        return await _productOrganizationUnitRepository.InsertAsync(link, autoSave: true);
    }

    [Fact]
    public async Task GenerateOrderNumberAsync_Should_Start_With_OR_Prefix_BranchCode_And_Todays_Date()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var branch = await CreateBranchAsync("00007");

            var orderNumber = await _orderManager.GenerateOrderNumberAsync(branch.Id);

            orderNumber.ShouldStartWith($"OR-00007-{DateTime.Now:yyyyMMdd}");
        });
    }

    [Fact]
    public async Task GenerateOrderNumberAsync_Should_Append_4_Character_Uppercase_Suffix()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var branch = await CreateBranchAsync("00007");
            var prefix = $"OR-00007-{DateTime.Now:yyyyMMdd}";

            var orderNumber = await _orderManager.GenerateOrderNumberAsync(branch.Id);

            var suffix = orderNumber[prefix.Length..];
            suffix.Length.ShouldBe(4);
            suffix.ShouldBe(suffix.ToUpper());
        });
    }

    [Fact]
    public async Task GenerateOrderNumberAsync_Should_Generate_Unique_Numbers()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var branch = await CreateBranchAsync();
            var numbers = new List<string>();

            for (var i = 0; i < 20; i++)
            {
                numbers.Add(await _orderManager.GenerateOrderNumberAsync(branch.Id));
            }

            numbers.Distinct().Count().ShouldBe(numbers.Count);
        });
    }

    [Fact]
    public async Task GenerateOrderNumberAsync_Should_Use_Each_Branchs_Own_Code()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var branchA = await CreateBranchAsync("00001");
            var branchB = await CreateBranchAsync("00002");

            var a = await _orderManager.GenerateOrderNumberAsync(branchA.Id);
            var b = await _orderManager.GenerateOrderNumberAsync(branchB.Id);

            a.ShouldStartWith("OR-00001-");
            b.ShouldStartWith("OR-00002-");
        });
    }

    [Fact]
    public async Task CreateOrderAsync_Should_Assign_Generated_Number_To_Order()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var branch = await CreateBranchAsync("00007");

            var order = await _orderManager.CreateOrderAsync(branch.Id);

            order.OrganizationUnitId.ShouldBe(branch.Id);
            order.OrderNumber.ShouldStartWith("OR-00007-");
        });
    }

    #region Fiyat/Maliyet Dondurma (REST-99)

    [Fact]
    public async Task AddLineAsync_Should_Freeze_UnitCost_From_ProductOrganizationUnit_Cost()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var branch = await CreateBranchAsync();
            var product = await CreateProductAsync(price: 50m);
            await CreateProductOrganizationUnitAsync(product.Id, branch.Id, cost: 22.5m);

            var order = await _orderManager.CreateOrderAsync(branch.Id);
            var line = await _orderManager.AddLineAsync(order, product.Id, quantity: 2, unitPrice: 50m);

            line.UnitPrice.ShouldBe(50m);
            line.UnitCost.ShouldBe(22.5m);
        });
    }

    [Fact]
    public async Task AddLineAsync_Should_Leave_UnitCost_Null_When_No_ProductOrganizationUnit_For_Branch()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var branch = await CreateBranchAsync();
            var product = await CreateProductAsync();
            // Bu üründen bu şube için hiç ProductOrganizationUnit kaydı yok.

            var order = await _orderManager.CreateOrderAsync(branch.Id);
            var line = await _orderManager.AddLineAsync(order, product.Id, quantity: 1, unitPrice: 50m);

            line.UnitCost.ShouldBeNull();
        });
    }

    [Fact]
    public async Task AddLineAsync_Should_Leave_UnitCost_Null_When_Cost_Not_Yet_Calculated()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var branch = await CreateBranchAsync();
            var product = await CreateProductAsync();
            // Kayıt var ama Cost hiç hesaplanmamış (null) - 0 ile karıştırılmamalı.
            await CreateProductOrganizationUnitAsync(product.Id, branch.Id, cost: null);

            var order = await _orderManager.CreateOrderAsync(branch.Id);
            var line = await _orderManager.AddLineAsync(order, product.Id, quantity: 1, unitPrice: 50m);

            line.UnitCost.ShouldBeNull();
        });
    }

    [Fact]
    public async Task AddLineAsync_Should_Read_Cost_From_Orders_Own_Branch_Only()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var branchA = await CreateBranchAsync("00001");
            var branchB = await CreateBranchAsync("00002");
            var product = await CreateProductAsync();
            await CreateProductOrganizationUnitAsync(product.Id, branchA.Id, cost: 10m);
            await CreateProductOrganizationUnitAsync(product.Id, branchB.Id, cost: 99m);

            var orderInBranchA = await _orderManager.CreateOrderAsync(branchA.Id);
            var line = await _orderManager.AddLineAsync(orderInBranchA, product.Id, quantity: 1, unitPrice: 50m);

            line.UnitCost.ShouldBe(10m);
        });
    }

    /// <summary>
    /// Kabul kriteri: "Ürün fiyatı sonradan değişse de geçmiş sipariş satırı değişmiyor."
    /// UnitPrice zaten değer olarak kopyalanıyordu (REST-97); burada asıl doğrulanan, DB'den
    /// yeniden okunan satırın da (ObjectMapper/EF üzerinden canlı referans OLMADIĞI için) donuk
    /// kalması. Aynı doğrulama UnitCost için de yapılıyor.
    /// </summary>
    [Fact]
    public async Task Existing_OrderLine_Should_Not_Change_When_Product_Price_Or_Cost_Changes_Later()
    {
        var orderRepository = GetRequiredService<IRepository<OrderEntity, Guid>>();

        var orderId = await WithUnitOfWorkAsync(async () =>
        {
            var branch = await CreateBranchAsync();
            var product = await CreateProductAsync(price: 50m);
            await CreateProductOrganizationUnitAsync(product.Id, branch.Id, cost: 20m);

            var order = await _orderManager.CreateOrderAsync(branch.Id);
            await _orderManager.AddLineAsync(order, product.Id, quantity: 1, unitPrice: 50m);
            await orderRepository.InsertAsync(order, autoSave: true);

            // Ürünün fiyatı ve şubedeki maliyeti, sipariş açıldıktan SONRA değişiyor.
            product.SetPrice(80m, "TRY");
            await _productRepository.UpdateAsync(product, autoSave: true);

            var productOrganizationUnit = await _productOrganizationUnitRepository.FirstOrDefaultAsync(
                x => x.ProductId == product.Id && x.OrganizationUnitId == branch.Id);
            productOrganizationUnit!.UpdateCost(999m, "TRY", Guid.NewGuid(), 1);
            await _productOrganizationUnitRepository.UpdateAsync(productOrganizationUnit, autoSave: true);

            return order.Id;
        });

        await WithUnitOfWorkAsync(async () =>
        {
            var reloadedOrder = await orderRepository.GetAsync(orderId);
            var reloadedLine = reloadedOrder.Lines.Single();

            reloadedLine.UnitPrice.ShouldBe(50m);
            reloadedLine.UnitCost.ShouldBe(20m);
        });
    }

    #endregion

    #region Masa Doluluk Koordinasyonu (REST-128)

    [Fact]
    public async Task CreateOrderAsync_Should_Occupy_Table_For_DineIn()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var branch = await CreateBranchAsync();
            var table = await CreateTableAsync(branch.Id);

            await _orderManager.CreateOrderAsync(branch.Id, ServiceType.DineIn, table.Id);

            var reloadedTable = await _tableRepository.GetAsync(table.Id);
            reloadedTable.IsOccupied.ShouldBeTrue();
        });
    }

    [Fact]
    public async Task CreateOrderAsync_Should_Not_Touch_Table_For_Takeaway()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var branch = await CreateBranchAsync();
            var table = await CreateTableAsync(branch.Id);

            await _orderManager.CreateOrderAsync(branch.Id, ServiceType.Takeaway);

            var reloadedTable = await _tableRepository.GetAsync(table.Id);
            reloadedTable.IsOccupied.ShouldBeFalse();
        });
    }

    [Fact]
    public async Task CreateOrderAsync_Should_Throw_When_Table_Already_Occupied()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var branch = await CreateBranchAsync();
            var table = await CreateTableAsync(branch.Id);
            await _orderManager.CreateOrderAsync(branch.Id, ServiceType.DineIn, table.Id);

            var exception = await Record.ExceptionAsync(() =>
                _orderManager.CreateOrderAsync(branch.Id, ServiceType.DineIn, table.Id));

            exception.ShouldNotBeNull();
            exception.ShouldBeOfType<BusinessException>();
            ((BusinessException)exception).Code.ShouldBe(OrderErrorCodes.TableAlreadyOccupied);
        });
    }

    [Fact]
    public async Task CloseOrderAsync_Should_Release_Table_For_DineIn()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var branch = await CreateBranchAsync();
            var table = await CreateTableAsync(branch.Id);
            var order = await _orderManager.CreateOrderAsync(branch.Id, ServiceType.DineIn, table.Id);
            var line = await _orderManager.AddLineAsync(order, Guid.NewGuid(), quantity: 1, unitPrice: 10m);
            order.FireLines(new[] { line }, DateTime.Now);
            order.MarkLineReady(line);
            order.MarkLineDelivered(line);
            order.AddPayment(PaymentType.Cash, 10m, tip: 0, DateTime.Now);

            await _orderManager.CloseOrderAsync(order);

            var reloadedTable = await _tableRepository.GetAsync(table.Id);
            reloadedTable.IsOccupied.ShouldBeFalse();
        });
    }

    [Fact]
    public async Task CancelOrderAsync_Should_Release_Table_For_DineIn()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var branch = await CreateBranchAsync();
            var table = await CreateTableAsync(branch.Id);
            var order = await _orderManager.CreateOrderAsync(branch.Id, ServiceType.DineIn, table.Id);

            await _orderManager.CancelOrderAsync(order, wasteReason: null, wasteReasonNote: null);

            var reloadedTable = await _tableRepository.GetAsync(table.Id);
            reloadedTable.IsOccupied.ShouldBeFalse();
            order.Status.ShouldBe(OrderStatus.Cancelled);
        });
    }

    /// <summary>
    /// Table, DineIn olmayan bir siparişle hiç ilişkilendirilemediğinden (bkz. Order.SetServiceType),
    /// CloseOrderAsync/CancelOrderAsync'in Takeaway/PickUp siparişlerde masa aramaya bile
    /// çalışmaması gerekiyor - order.TableId zaten null olacağından bu örtük olarak doğrulanıyor.
    /// </summary>
    [Fact]
    public async Task CloseOrderAsync_Should_Not_Throw_For_Non_DineIn_Order()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var branch = await CreateBranchAsync();
            var order = await _orderManager.CreateOrderAsync(branch.Id, ServiceType.Takeaway);
            var line = await _orderManager.AddLineAsync(order, Guid.NewGuid(), quantity: 1, unitPrice: 10m);
            order.FireLines(new[] { line }, DateTime.Now);
            order.MarkLineReady(line);
            order.MarkLineDelivered(line);
            order.AddPayment(PaymentType.Cash, 10m, tip: 0, DateTime.Now);

            await Should.NotThrowAsync(() => _orderManager.CloseOrderAsync(order));

            order.Status.ShouldBe(OrderStatus.Closed);
        });
    }

    #endregion
}
