using System;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Restaurant.Order.Entities;
using Restaurant.Order.EntityFrameworkCore;
using Restaurant.Order.Services;
using Restaurant.Products.Entities;
using Restaurant.Shared.Data;
using Shouldly;
using Volo.Abp;
using Volo.Abp.Data;
using Volo.Abp.Domain.Repositories;
using Volo.Abp.EntityFrameworkCore;
using Volo.Abp.Identity;
using Volo.Abp.Uow;
using Xunit;
using OrderEntity = Restaurant.Order.Entities.Order;
using OrderSequenceEntity = Restaurant.Order.Entities.OrderSequence;

namespace Restaurant.Order.Tests.DomainServices;

/// <summary>
/// OrderManager.GenerateOrderNumberAsync'in şube+gün bazlı benzersiz numara üretimini ve
/// eşzamanlılık koruması (retry-on-conflict) davranışını doğruluyor. InventoryManager_Tests'teki
/// aynı teknik: test host'u tek bağlantılı SQLite kullandığından gerçek iki thread'i yarıştırmak
/// mümkün değil, bu yüzden çakışma SavingChanges kancasıyla deterministik olarak simüle ediliyor.
/// </summary>
public class OrderManager_Tests : OrderIntegrationTestBase
{
    private readonly OrderManager _orderManager;
    private readonly IRepository<OrganizationUnit, Guid> _organizationUnitRepository;
    private readonly IRepository<Product, Guid> _productRepository;
    private readonly IRepository<ProductOrganizationUnit, Guid> _productOrganizationUnitRepository;
    private readonly IRepository<Table, Guid> _tableRepository;
    private readonly IDbContextProvider<OrderDbContext> _dbContextProvider;
    private readonly IUnitOfWorkManager _unitOfWorkManager;

    public OrderManager_Tests()
    {
        _orderManager = GetRequiredService<OrderManager>();
        _organizationUnitRepository = GetRequiredService<IRepository<OrganizationUnit, Guid>>();
        _productRepository = GetRequiredService<IRepository<Product, Guid>>();
        _productOrganizationUnitRepository = GetRequiredService<IRepository<ProductOrganizationUnit, Guid>>();
        _tableRepository = GetRequiredService<IRepository<Table, Guid>>();
        _dbContextProvider = GetRequiredService<IDbContextProvider<OrderDbContext>>();
        _unitOfWorkManager = GetRequiredService<IUnitOfWorkManager>();
    }

    private async Task<Table> CreateTableAsync(Guid organizationUnitId, string number = "1")
    {
        var table = new Table(Guid.NewGuid(), organizationUnitId, number);
        return await _tableRepository.InsertAsync(table, autoSave: true);
    }

    private async Task<OrderDbContext> GetDbContextAsync()
    {
        return await _dbContextProvider.GetDbContextAsync();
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
            link.UpdateCost(cost.Value, "TRY");
        }

        return await _productOrganizationUnitRepository.InsertAsync(link, autoSave: true);
    }

    [Fact]
    public async Task Should_Generate_Order_Number_With_BranchCode_Date_And_Sequence()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var branch = await CreateBranchAsync("00007");

            var orderNumber = await _orderManager.GenerateOrderNumberAsync(branch.Id);

            orderNumber.ShouldBe($"00007-{DateTime.Now:yyyyMMdd}-0001");
        });
    }

    [Fact]
    public async Task Should_Generate_Sequential_Numbers_For_Same_Branch_And_Day()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var branch = await CreateBranchAsync();

            var first = await _orderManager.GenerateOrderNumberAsync(branch.Id);
            var second = await _orderManager.GenerateOrderNumberAsync(branch.Id);
            var third = await _orderManager.GenerateOrderNumberAsync(branch.Id);

            first.ShouldEndWith("-0001");
            second.ShouldEndWith("-0002");
            third.ShouldEndWith("-0003");
        });
    }

    [Fact]
    public async Task Should_Generate_Independent_Sequences_For_Different_Branches()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var branchA = await CreateBranchAsync("00001");
            var branchB = await CreateBranchAsync("00002");

            var a1 = await _orderManager.GenerateOrderNumberAsync(branchA.Id);
            var b1 = await _orderManager.GenerateOrderNumberAsync(branchB.Id);
            var a2 = await _orderManager.GenerateOrderNumberAsync(branchA.Id);

            a1.ShouldEndWith("-0001");
            b1.ShouldEndWith("-0001");
            a2.ShouldEndWith("-0002");
        });
    }

    [Fact]
    public async Task CreateOrderAsync_Should_Assign_Generated_Number_To_Order()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var branch = await CreateBranchAsync();

            var order = await _orderManager.CreateOrderAsync(branch.Id);

            order.OrganizationUnitId.ShouldBe(branch.Id);
            order.OrderNumber.ShouldEndWith("-0001");
        });
    }

    #region Eşzamanlılık koruması

    /// <summary>
    /// Günün ilk siparişi zaten üretilmiş (sayaç satırı var) durumda, o satırın eşzamanlı
    /// UPDATE'i (ConcurrencyStamp uyuşmazlığı) simüle ediliyor - OrderManager bunu yakalayıp
    /// taze veriyle yeniden denemeli ve sonuçta doğru (çakışmasız) bir numara üretmeli.
    /// </summary>
    [Fact]
    public async Task Should_Retry_And_Succeed_When_Sequence_Update_Conflicts()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var branch = await CreateBranchAsync();

            // Günün ilk sayaç satırını oluştur (bu çağrı insert yapar, update değil).
            await _orderManager.GenerateOrderNumberAsync(branch.Id);

            var dbContext = await GetDbContextAsync();

            void StaleOnce(object? sender, SavingChangesEventArgs args)
            {
                dbContext.SavingChanges -= StaleOnce;
                var entry = dbContext.ChangeTracker.Entries<OrderSequenceEntity>()
                    .FirstOrDefault(e => e.State == EntityState.Modified);
                if (entry != null)
                {
                    entry.OriginalValues["ConcurrencyStamp"] = Guid.NewGuid().ToString();
                }
            }

            dbContext.SavingChanges += StaleOnce;

            // İkinci numara isteği bir UPDATE tetikler; ilk deneme AbpDbConcurrencyException'a
            // çarpacak, OrderManager entry'yi taze veriyle yeniden yükleyip ikinci denemede
            // (kanca zaten kendini abone iptal etti) baştan başlayacak.
            var second = await _orderManager.GenerateOrderNumberAsync(branch.Id);

            second.ShouldEndWith("-0002");
        });
    }

    /// <summary>
    /// Retry sınırı (3 deneme) tükendiğinde çıplak AbpDbConcurrencyException yerine temiz bir
    /// BusinessException(OrderNumberConcurrencyConflict) fırlatılmalı.
    /// </summary>
    [Fact]
    public async Task Should_Throw_BusinessException_When_Update_Retries_Exhausted()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var branch = await CreateBranchAsync();
            await _orderManager.GenerateOrderNumberAsync(branch.Id);

            var dbContext = await GetDbContextAsync();

            void KeepStale(object? sender, SavingChangesEventArgs args)
            {
                var entry = dbContext.ChangeTracker.Entries<OrderSequenceEntity>()
                    .FirstOrDefault(e => e.State == EntityState.Modified);
                if (entry != null)
                {
                    entry.OriginalValues["ConcurrencyStamp"] = Guid.NewGuid().ToString();
                }
            }

            dbContext.SavingChanges += KeepStale;
            try
            {
                var exception = await Record.ExceptionAsync(async () =>
                    await _orderManager.GenerateOrderNumberAsync(branch.Id));

                exception.ShouldNotBeNull();
                exception.ShouldBeOfType<BusinessException>();
                ((BusinessException)exception).Code.ShouldBe(OrderErrorCodes.OrderNumberConcurrencyConflict);
            }
            finally
            {
                dbContext.SavingChanges -= KeepStale;

                var trackedEntry = dbContext.ChangeTracker.Entries<OrderSequenceEntity>()
                    .FirstOrDefault(e => e.State == EntityState.Modified);
                if (trackedEntry != null)
                {
                    await trackedEntry.ReloadAsync();
                }
            }
        });
    }

    /// <summary>
    /// Şubenin GÜNÜN İLK siparişi için henüz sayaç satırı yokken iki eşzamanlı istek geldiğinde
    /// (ör. iki garson aynı anda ilk siparişi açtığında), her ikisi de "satır yok" görüp INSERT
    /// dener - biri unique index'e (OrganizationUnitId, SequenceDate) çarpar. Burada "diğer
    /// işlem"in INSERT'i, kendi SavingChanges kancamızın İÇİNDE, aynı bağlantıyı paylaşan ayrı bir
    /// DbContext üzerinden gerçekten commit edilerek simüle ediliyor - bu yüzden bizim insert'imiz
    /// GERÇEKTEN unique constraint violation'a çarpar (DbUpdateException, concurrency değil).
    /// OrderManager bunu yakalayıp entry'yi detach edip yeniden denemeli; ikinci denemede sayaç
    /// satırının artık var olduğunu görüp UPDATE'e geçmeli.
    /// </summary>
    [Fact]
    public async Task Should_Retry_And_Succeed_When_First_Order_Of_Day_Inserts_Race()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var branch = await CreateBranchAsync();
            var dbContext = await GetDbContextAsync();
            var today = DateTime.Now.Date;

            void InsertCompetingSequenceOnce(object? sender, SavingChangesEventArgs args)
            {
                dbContext.SavingChanges -= InsertCompetingSequenceOnce;

                var options = new DbContextOptionsBuilder<OrderDbContext>()
                    .UseSqlite(dbContext.Database.GetDbConnection())
                    .Options;

                using var competingContext = new OrderDbContext(options);
                competingContext.Database.AutoTransactionBehavior = AutoTransactionBehavior.Never;
                competingContext.OrderSequences.Add(new OrderSequenceEntity(Guid.NewGuid(), branch.Id, today));
                competingContext.SaveChanges();
            }

            dbContext.SavingChanges += InsertCompetingSequenceOnce;

            var orderNumber = await _orderManager.GenerateOrderNumberAsync(branch.Id);

            // "Diğer işlem" zaten 0001'i almış oldu; bizim retry'ımız sayaç satırının var
            // olduğunu görüp UPDATE ile 0002 üretmeli - çakışma olmadan, numara tekrar etmeden.
            orderNumber.ShouldEndWith("-0002");
        });
    }

    #endregion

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
            productOrganizationUnit!.UpdateCost(999m, "TRY");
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
