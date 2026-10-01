using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Restaurant.Order.Entities;
using Restaurant.Order.Repositories;
using Restaurant.Order.Services;
using Restaurant.Shared.Authority;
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
    private readonly ICurrentTerminal _currentTerminal;
    private readonly IWriteAuthorityContext _writeAuthorityContext;
    private readonly IOrderSequenceRepository _orderSequenceRepository;
    private readonly IRepository<OrganizationUnit, Guid> _organizationUnitRepository;
    private readonly IRepository<Product, Guid> _productRepository;
    private readonly IRepository<ProductVariant, Guid> _productVariantRepository;
    private readonly IRepository<ProductOrganizationUnit, Guid> _productOrganizationUnitRepository;
    private readonly IRepository<ProductVariantPrice, Guid> _productVariantPriceRepository;
    private readonly IRepository<ModifierGroup, Guid> _modifierGroupRepository;
    private readonly IRepository<ModifierOption, Guid> _modifierOptionRepository;
    private readonly IRepository<ModifierOptionOrganizationUnit, Guid> _modifierOptionOrganizationUnitRepository;
    private readonly IRepository<ProductModifierGroupAssignment, Guid> _productModifierGroupAssignmentRepository;
    private readonly IRepository<Menu, Guid> _menuRepository;
    private readonly IRepository<MenuItem, Guid> _menuItemRepository;
    private readonly IRepository<Campaign, Guid> _campaignRepository;
    private readonly IRepository<Table, Guid> _tableRepository;
    private readonly IRepository<OrderEntity, Guid> _orderRepository;
    private readonly BranchOperationStateManager _branchOperationStateManager;

    public OrderManager_Tests()
    {
        _orderManager = GetRequiredService<OrderManager>();
        _currentTerminal = GetRequiredService<ICurrentTerminal>();
        _writeAuthorityContext = GetRequiredService<IWriteAuthorityContext>();
        _orderSequenceRepository = GetRequiredService<IOrderSequenceRepository>();
        _branchOperationStateManager = GetRequiredService<BranchOperationStateManager>();
        _organizationUnitRepository = GetRequiredService<IRepository<OrganizationUnit, Guid>>();
        _productRepository = GetRequiredService<IRepository<Product, Guid>>();
        _productVariantRepository = GetRequiredService<IRepository<ProductVariant, Guid>>();
        _productOrganizationUnitRepository = GetRequiredService<IRepository<ProductOrganizationUnit, Guid>>();
        _productVariantPriceRepository = GetRequiredService<IRepository<ProductVariantPrice, Guid>>();
        _modifierGroupRepository = GetRequiredService<IRepository<ModifierGroup, Guid>>();
        _modifierOptionRepository = GetRequiredService<IRepository<ModifierOption, Guid>>();
        _modifierOptionOrganizationUnitRepository = GetRequiredService<IRepository<ModifierOptionOrganizationUnit, Guid>>();
        _productModifierGroupAssignmentRepository = GetRequiredService<IRepository<ProductModifierGroupAssignment, Guid>>();
        _menuRepository = GetRequiredService<IRepository<Menu, Guid>>();
        _menuItemRepository = GetRequiredService<IRepository<MenuItem, Guid>>();
        _campaignRepository = GetRequiredService<IRepository<Campaign, Guid>>();
        _tableRepository = GetRequiredService<IRepository<Table, Guid>>();
        _orderRepository = GetRequiredService<IRepository<OrderEntity, Guid>>();
    }

    private async Task CreateVariantPriceAsync(Guid productVariantId, Guid organizationUnitId, SalesChannel? salesChannel, decimal price)
    {
        var variantPrice = new ProductVariantPrice(Guid.NewGuid(), productVariantId, organizationUnitId, salesChannel, price);
        await _productVariantPriceRepository.InsertAsync(variantPrice, autoSave: true);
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

    /// <summary>
    /// bkz. REST-203 - Product artık fiyatsız şemsiye kayıt; fiyat/birim/para birimi tek varyantlı
    /// ürünün ProductVariant'ında tutuluyor. Testler tarihsel olarak "ürün" ile ilgilendiği için
    /// (fiyat/maliyet dondurma, AddLineAsync) burada asıl döndürülen - ve OrderLine/ProductOrganizationUnit
    /// tarafından referans alınan - şey varyanttır.
    /// </summary>
    private async Task<ProductVariant> CreateProductAsync(decimal price = 50m)
    {
        var product = new Product(
            Guid.NewGuid(),
            $"Product-{Guid.NewGuid():N}",
            $"SKU-{Guid.NewGuid():N}".Substring(0, 15),
            Guid.NewGuid());
        await _productRepository.InsertAsync(product, autoSave: true);

        var variant = new ProductVariant(
            Guid.NewGuid(),
            product.Id,
            name: null,
            code: $"VAR-{Guid.NewGuid():N}".Substring(0, 15),
            price: price,
            unit: "adet",
            currency: "TRY",
            isDefault: true);

        return await _productVariantRepository.InsertAsync(variant, autoSave: true);
    }

    private async Task<ProductOrganizationUnit> CreateProductOrganizationUnitAsync(
        Guid productVariantId,
        Guid organizationUnitId,
        decimal? cost = null)
    {
        var link = new ProductOrganizationUnit(Guid.NewGuid(), productVariantId, organizationUnitId);
        if (cost.HasValue)
        {
            link.UpdateCost(cost.Value, "TRY", Guid.NewGuid(), 1);
        }

        return await _productOrganizationUnitRepository.InsertAsync(link, autoSave: true);
    }

    /// <summary>
    /// bkz. REST-294 - bulut bağlamında terminal yoktur; segment `C` olur ve sıra 1'den başlar.
    /// Eski format (OR-{şube}-{tarih}{4 hane rastgele}) REST-308 nedeniyle terk edildi.
    /// </summary>
    [Fact]
    public async Task GenerateOrderNumberAsync_Should_Use_Branch_Cloud_Terminal_Date_And_Sequence()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var branch = await CreateBranchAsync("00007");

            var orderNumber = await _orderManager.GenerateOrderNumberAsync(branch.Id);

            orderNumber.ShouldBe($"OR-00007-C-{DateTime.Now:yyyyMMdd}-000001");
        });
    }

    /// <summary>
    /// REST-308'in ta kendisi: eski uygulamada aynı şubede aynı gün açılan siparişler 65.536'lık
    /// tek rastgele havuzu paylaşıyordu ve çakışan numara unique index'i ihlal edip siparişin
    /// açılmasını engelliyordu. Sayaç deterministik olduğu için çakışma artık İMKÂNSIZ.
    ///
    /// Eski regresyon testi yalnızca 20 numara üretiyordu; 20 örnekte çakışma olasılığı binde
    /// 0,3 olduğu için test her koşuda yeşil kalıyor ve bug'ı hiç yakalamıyordu. Örneklem 500'e
    /// çıkarıldı — eski uygulamada bu boyutta çakışma olasılığı %85'tir.
    /// </summary>
    [Fact]
    public async Task GenerateOrderNumberAsync_Should_Never_Collide_Within_The_Same_Branch_And_Day()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var branch = await CreateBranchAsync();
            var numbers = new List<string>();

            for (var i = 0; i < 500; i++)
            {
                numbers.Add(await _orderManager.GenerateOrderNumberAsync(branch.Id));
            }

            numbers.Distinct().Count().ShouldBe(numbers.Count);
        });
    }

    /// <summary>Sıra boşluksuz ve monoton artar; ilk numara 1'dir (eski entity 2'den başlıyordu).</summary>
    [Fact]
    public async Task GenerateOrderNumberAsync_Should_Increase_Without_Gaps_Starting_At_One()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var branch = await CreateBranchAsync("00007");

            var first = await _orderManager.GenerateOrderNumberAsync(branch.Id);
            var second = await _orderManager.GenerateOrderNumberAsync(branch.Id);
            var third = await _orderManager.GenerateOrderNumberAsync(branch.Id);

            first.ShouldEndWith("-000001");
            second.ShouldEndWith("-000002");
            third.ShouldEndWith("-000003");
        });
    }

    /// <summary>
    /// bkz. REST-294 - iki terminal AYNI sıra numarasını üretebilir ama sipariş numaraları
    /// terminal segmenti sayesinde asla eşit olamaz. Offline'da bu, iki kutu terminalinin
    /// merkezî sayaç olmadan çakışmadan çalışabilmesinin tek sebebidir.
    /// </summary>
    [Fact]
    public async Task Two_Terminals_In_The_Same_Branch_Should_Never_Produce_The_Same_Number()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var branch = await CreateBranchAsync("00007");
            var terminalA = Guid.NewGuid();
            var terminalB = Guid.NewGuid();

            string a1, a2, b1;
            using (_writeAuthorityContext.Change(WriteAuthority.Branch(branch.Id)))
            {
                using (_currentTerminal.Change(terminalA, "KASA1"))
                {
                    a1 = await _orderManager.GenerateOrderNumberAsync(branch.Id);
                    a2 = await _orderManager.GenerateOrderNumberAsync(branch.Id);
                }

                using (_currentTerminal.Change(terminalB, "KASA2"))
                {
                    b1 = await _orderManager.GenerateOrderNumberAsync(branch.Id);
                }
            }

            a1.ShouldBe($"OR-00007-KASA1-{DateTime.Now:yyyyMMdd}-000001");
            a2.ShouldBe($"OR-00007-KASA1-{DateTime.Now:yyyyMMdd}-000002");

            // Terminal B kendi sayacına sahip: sıra yine 1, ama numara farklı.
            b1.ShouldBe($"OR-00007-KASA2-{DateTime.Now:yyyyMMdd}-000001");
            b1.ShouldNotBe(a1);
        });
    }

    /// <summary>
    /// Şube otoritesinde terminal atanmamışsa sipariş açılmaz — sessizce varsayılan bir
    /// terminale düşmek, yanlış numaralanmış siparişi ancak mutabakatta görünür kılardı.
    /// </summary>
    [Fact]
    public async Task Branch_Authority_Without_Terminal_Should_Be_Rejected()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var branch = await CreateBranchAsync();

            using (_writeAuthorityContext.Change(WriteAuthority.Branch(branch.Id)))
            {
                var exception = await Assert.ThrowsAsync<BusinessException>(
                    () => _orderManager.GenerateOrderNumberAsync(branch.Id));

                exception.Code.ShouldBe(OrderErrorCodes.OrderTerminalRequired);
            }
        });
    }

    /// <summary>
    /// Aynı Unit of Work içinde ikinci sipariş açıldığında sayaç satırı MÜKERRER oluşmamalı.
    /// `FirstOrDefaultAsync` change tracker'a bakmadığı için bu, repository'de `Local` kontrolü
    /// olmasaydı unique index ihlaliyle patlardı.
    /// </summary>
    [Fact]
    public async Task Second_Number_In_The_Same_Unit_Of_Work_Should_Reuse_The_Same_Sequence_Row()
    {
        Guid branchId = Guid.Empty;

        // Aynı UoW içinde iki numara: ikincisi, henüz KAYDEDİLMEMİŞ sayaç satırını bulmak
        // zorunda. Bulamazsa ikinci bir satır ekler ve commit anında unique index patlar.
        await WithUnitOfWorkAsync(async () =>
        {
            var branch = await CreateBranchAsync("00007");
            branchId = branch.Id;

            await _orderManager.GenerateOrderNumberAsync(branchId);
            await _orderManager.GenerateOrderNumberAsync(branchId);
        });

        // Doğrulama commit SONRASI, ayrı bir UoW'de yapılır: sorgu change tracker'a bakmaz,
        // yazılmamış satırı göremez.
        await WithUnitOfWorkAsync(async () =>
        {
            var rows = await _orderSequenceRepository.GetListAsync(x => x.OrganizationUnitId == branchId);

            rows.Count.ShouldBe(1);
            rows[0].LastNumber.ShouldBe(2);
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
            var line = await _orderManager.AddLineAsync(order, product.Id, quantity: 2);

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
            var line = await _orderManager.AddLineAsync(order, product.Id, quantity: 1);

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
            var line = await _orderManager.AddLineAsync(order, product.Id, quantity: 1);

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
            var line = await _orderManager.AddLineAsync(orderInBranchA, product.Id, quantity: 1);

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
            await _orderManager.AddLineAsync(order, product.Id, quantity: 1);
            await orderRepository.InsertAsync(order, autoSave: true);

            // Ürünün fiyatı ve şubedeki maliyeti, sipariş açıldıktan SONRA değişiyor.
            product.SetPrice(80m, "TRY");
            await _productVariantRepository.UpdateAsync(product, autoSave: true);

            var productOrganizationUnit = await _productOrganizationUnitRepository.FirstOrDefaultAsync(
                x => x.ProductVariantId == product.Id && x.OrganizationUnitId == branch.Id);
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

    #region KDV (REST-181)

    private async Task<(ProductVariant Variant, Product Product, ProductCategory Category)> CreateProductWithCategoryAsync(
        decimal? productTaxRate = null, decimal? categoryTaxRate = null)
    {
        var categoryRepository = GetRequiredService<IRepository<ProductCategory, Guid>>();
        var category = new ProductCategory(
            Guid.NewGuid(), $"Cat-{Guid.NewGuid():N}", $"CAT-{Guid.NewGuid():N}".Substring(0, 15));
        category.SetTaxRate(categoryTaxRate);
        await categoryRepository.InsertAsync(category, autoSave: true);

        var product = new Product(
            Guid.NewGuid(), $"Product-{Guid.NewGuid():N}", $"SKU-{Guid.NewGuid():N}".Substring(0, 15), category.Id);
        product.SetTaxRate(productTaxRate);
        await _productRepository.InsertAsync(product, autoSave: true);

        var variant = new ProductVariant(
            Guid.NewGuid(), product.Id, name: null, code: $"VAR-{Guid.NewGuid():N}".Substring(0, 15),
            price: 50m, unit: "adet", currency: "TRY", isDefault: true);
        await _productVariantRepository.InsertAsync(variant, autoSave: true);

        return (variant, product, category);
    }

    [Fact]
    public async Task AddLineAsync_Should_Freeze_TaxRate_From_Product_Override()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var branch = await CreateBranchAsync();
            var (variant, _, _) = await CreateProductWithCategoryAsync(productTaxRate: 1m, categoryTaxRate: 8m);

            var order = await _orderManager.CreateOrderAsync(branch.Id);
            var line = await _orderManager.AddLineAsync(order, variant.Id, quantity: 1);

            line.TaxRate.ShouldBe(1m);
        });
    }

    [Fact]
    public async Task AddLineAsync_Should_Freeze_TaxRate_From_Category_When_Product_Has_No_Override()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var branch = await CreateBranchAsync();
            var (variant, _, _) = await CreateProductWithCategoryAsync(productTaxRate: null, categoryTaxRate: 8m);

            var order = await _orderManager.CreateOrderAsync(branch.Id);
            var line = await _orderManager.AddLineAsync(order, variant.Id, quantity: 1);

            line.TaxRate.ShouldBe(8m);
        });
    }

    [Fact]
    public async Task AddLineAsync_Should_Freeze_TaxRate_From_Setting_When_No_Override_Anywhere()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var branch = await CreateBranchAsync();
            var (variant, _, _) = await CreateProductWithCategoryAsync(productTaxRate: null, categoryTaxRate: null);

            var order = await _orderManager.CreateOrderAsync(branch.Id);
            var line = await _orderManager.AddLineAsync(order, variant.Id, quantity: 1);

            line.TaxRate.ShouldBe(10m); // bkz. ProductSettingDefinitionProvider.DefaultTaxRatePercentage
        });
    }

    /// <summary>
    /// bkz. ProductCategoryAppService.DeleteAsync - yalnızca alt kategori var mı diye kontrol
    /// ediyor, kendisine bağlı ürün var mı diye BAKMIYOR - bu yüzden bir ürünün kategorisi,
    /// ürün oluşturulduktan SONRA silinmiş olabilir. AddLineAsync bu durumda hata fırlatmak
    /// yerine ayar varsayılanına düşmeli (bkz. OrderManager.GetEffectiveTaxRateAsync - FindAsync).
    /// </summary>
    [Fact]
    public async Task AddLineAsync_Should_Not_Throw_When_Products_Category_No_Longer_Exists()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var categoryRepository = GetRequiredService<IRepository<ProductCategory, Guid>>();
            var branch = await CreateBranchAsync();
            var (variant, _, category) = await CreateProductWithCategoryAsync(productTaxRate: null, categoryTaxRate: 8m);
            await categoryRepository.DeleteAsync(category, autoSave: true);

            var order = await _orderManager.CreateOrderAsync(branch.Id);
            var line = await _orderManager.AddLineAsync(order, variant.Id, quantity: 1);

            line.TaxRate.ShouldBe(10m);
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
            var product = await CreateProductAsync(price: 10m);
            var line = await _orderManager.AddLineAsync(order, product.Id, quantity: 1);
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
            var product = await CreateProductAsync(price: 10m);
            var line = await _orderManager.AddLineAsync(order, product.Id, quantity: 1);
            order.FireLines(new[] { line }, DateTime.Now);
            order.MarkLineReady(line);
            order.MarkLineDelivered(line);
            order.AddPayment(PaymentType.Cash, 10m, tip: 0, DateTime.Now);

            await Should.NotThrowAsync(() => _orderManager.CloseOrderAsync(order));

            order.Status.ShouldBe(OrderStatus.Closed);
        });
    }

    #endregion

    #region Şube+Kanal Bazlı Fiyat (REST-180)

    [Fact]
    public async Task AddLineAsync_Should_Fall_Back_To_Variant_Default_Price_When_No_Override_Exists()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var branch = await CreateBranchAsync();
            var product = await CreateProductAsync(price: 50m);

            var order = await _orderManager.CreateOrderAsync(branch.Id, salesChannel: SalesChannel.OnlinePlatform);
            var line = await _orderManager.AddLineAsync(order, product.Id, quantity: 1);

            line.UnitPrice.ShouldBe(50m);
        });
    }

    [Fact]
    public async Task AddLineAsync_Should_Use_Branch_Price_When_No_Channel_Specific_Override_Exists()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var branch = await CreateBranchAsync();
            var product = await CreateProductAsync(price: 50m);
            await CreateVariantPriceAsync(product.Id, branch.Id, salesChannel: null, price: 45m);

            var order = await _orderManager.CreateOrderAsync(branch.Id, salesChannel: SalesChannel.Phone);
            var line = await _orderManager.AddLineAsync(order, product.Id, quantity: 1);

            line.UnitPrice.ShouldBe(45m);
        });
    }

    [Fact]
    public async Task AddLineAsync_Should_Prefer_Channel_Specific_Price_Over_Branch_And_Default()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var branch = await CreateBranchAsync();
            var product = await CreateProductAsync(price: 50m);
            await CreateVariantPriceAsync(product.Id, branch.Id, salesChannel: null, price: 45m);
            await CreateVariantPriceAsync(product.Id, branch.Id, salesChannel: SalesChannel.OnlinePlatform, price: 60m);

            var order = await _orderManager.CreateOrderAsync(branch.Id, salesChannel: SalesChannel.OnlinePlatform);
            var line = await _orderManager.AddLineAsync(order, product.Id, quantity: 1);

            line.UnitPrice.ShouldBe(60m);
        });
    }

    [Fact]
    public async Task AddLineAsync_Should_Not_Use_Another_Branchs_Price_Override()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var branchA = await CreateBranchAsync("00001");
            var branchB = await CreateBranchAsync("00002");
            var product = await CreateProductAsync(price: 50m);
            await CreateVariantPriceAsync(product.Id, branchB.Id, salesChannel: null, price: 999m);

            var order = await _orderManager.CreateOrderAsync(branchA.Id, salesChannel: SalesChannel.InStore);
            var line = await _orderManager.AddLineAsync(order, product.Id, quantity: 1);

            line.UnitPrice.ShouldBe(50m);
        });
    }

    #endregion

    #region Modifier Grupları (REST-183)

    /// <summary>bkz. REST-183b - ExtraCharge/aktiflik artık şubeye özel (ModifierOptionOrganizationUnit); helper bu satırı da oluşturur.</summary>
    private async Task<(ModifierGroup Group, ModifierOption Option)> CreateModifierGroupWithOptionAsync(
        Guid productId, Guid organizationUnitId, bool isRequired, ModifierSelectionType selectionType, decimal extraCharge = 0m, bool optionActive = true)
    {
        var group = new ModifierGroup(
            Guid.NewGuid(), $"Group-{Guid.NewGuid():N}", $"MG-{Guid.NewGuid():N}".Substring(0, 15),
            isRequired, selectionType);
        await _modifierGroupRepository.InsertAsync(group, autoSave: true);

        var option = new ModifierOption(Guid.NewGuid(), group.Id, "Test Option");
        await _modifierOptionRepository.InsertAsync(option, autoSave: true);

        await CreateModifierOptionBranchSettingAsync(option.Id, organizationUnitId, extraCharge, optionActive);

        await _productModifierGroupAssignmentRepository.InsertAsync(
            new ProductModifierGroupAssignment(Guid.NewGuid(), productId, group.Id), autoSave: true);

        return (group, option);
    }

    private async Task CreateModifierOptionBranchSettingAsync(Guid modifierOptionId, Guid organizationUnitId, decimal extraCharge = 0m, bool isAvailableForSale = true)
    {
        var branchSetting = new ModifierOptionOrganizationUnit(Guid.NewGuid(), modifierOptionId, organizationUnitId);
        if (isAvailableForSale) branchSetting.Enable();
        branchSetting.SetExtraCharge(extraCharge);
        await _modifierOptionOrganizationUnitRepository.InsertAsync(branchSetting, autoSave: true);
    }

    [Fact]
    public async Task AddLineAsync_Should_Succeed_Without_Selecting_From_Optional_Group()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var branch = await CreateBranchAsync();
            var product = await CreateProductAsync(price: 100m);
            var productEntity = await _productRepository.GetAsync((await _productVariantRepository.GetAsync(product.Id)).ProductId);
            await CreateModifierGroupWithOptionAsync(productEntity.Id, branch.Id, isRequired: false, ModifierSelectionType.Multi);

            var order = await _orderManager.CreateOrderAsync(branch.Id);
            var line = await _orderManager.AddLineAsync(order, product.Id, quantity: 1);

            line.ModifierChargeAmount.ShouldBe(0m);
            line.SelectedModifiers.ShouldBeEmpty();
        });
    }

    [Fact]
    public async Task AddLineAsync_Should_Throw_When_Required_Group_Not_Selected()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var branch = await CreateBranchAsync();
            var product = await CreateProductAsync(price: 100m);
            var productId = (await _productVariantRepository.GetAsync(product.Id)).ProductId;
            await CreateModifierGroupWithOptionAsync(productId, branch.Id, isRequired: true, ModifierSelectionType.Single);

            var order = await _orderManager.CreateOrderAsync(branch.Id);

            var exception = await Assert.ThrowsAsync<BusinessException>(async () =>
                await _orderManager.AddLineAsync(order, product.Id, quantity: 1));

            exception.Code.ShouldBe(OrderErrorCodes.RequiredModifierGroupNotSelected);
        });
    }

    [Fact]
    public async Task AddLineAsync_Should_Throw_When_SingleSelect_Group_Has_Multiple_Selections()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var branch = await CreateBranchAsync();
            var product = await CreateProductAsync(price: 100m);
            var productId = (await _productVariantRepository.GetAsync(product.Id)).ProductId;
            var (group, firstOption) = await CreateModifierGroupWithOptionAsync(productId, branch.Id, isRequired: false, ModifierSelectionType.Single);
            var secondOption = new ModifierOption(Guid.NewGuid(), group.Id, "Second Option");
            await _modifierOptionRepository.InsertAsync(secondOption, autoSave: true);
            await CreateModifierOptionBranchSettingAsync(secondOption.Id, branch.Id);

            var order = await _orderManager.CreateOrderAsync(branch.Id);

            var exception = await Assert.ThrowsAsync<BusinessException>(async () =>
                await _orderManager.AddLineAsync(order, product.Id, quantity: 1, new List<Guid> { firstOption.Id, secondOption.Id }));

            exception.Code.ShouldBe(OrderErrorCodes.MultipleOptionsSelectedForSingleSelectGroup);
        });
    }

    [Fact]
    public async Task AddLineAsync_Should_Throw_When_Option_Not_Assigned_To_Product()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var branch = await CreateBranchAsync();
            var product = await CreateProductAsync(price: 100m);
            var unrelatedProduct = await CreateProductAsync(price: 50m);
            var unrelatedProductId = (await _productVariantRepository.GetAsync(unrelatedProduct.Id)).ProductId;
            var (_, foreignOption) = await CreateModifierGroupWithOptionAsync(unrelatedProductId, branch.Id, isRequired: false, ModifierSelectionType.Multi);

            var order = await _orderManager.CreateOrderAsync(branch.Id);

            var exception = await Assert.ThrowsAsync<BusinessException>(async () =>
                await _orderManager.AddLineAsync(order, product.Id, quantity: 1, new List<Guid> { foreignOption.Id }));

            exception.Code.ShouldBe(OrderErrorCodes.ModifierOptionNotApplicableToProduct);
        });
    }

    [Fact]
    public async Task AddLineAsync_Should_Throw_When_Option_Is_Inactive()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var branch = await CreateBranchAsync();
            var product = await CreateProductAsync(price: 100m);
            var productId = (await _productVariantRepository.GetAsync(product.Id)).ProductId;
            var (_, option) = await CreateModifierGroupWithOptionAsync(productId, branch.Id, isRequired: false, ModifierSelectionType.Multi, optionActive: false);

            var order = await _orderManager.CreateOrderAsync(branch.Id);

            var exception = await Assert.ThrowsAsync<BusinessException>(async () =>
                await _orderManager.AddLineAsync(order, product.Id, quantity: 1, new List<Guid> { option.Id }));

            exception.Code.ShouldBe(OrderErrorCodes.ModifierOptionInactive);
        });
    }

    /// <summary>bkz. REST-183 - kullanıcı kararı: modifier ek ücreti ADET BAŞINA uygulanır (LineTotal = Quantity*(UnitPrice+ModifierChargeAmount)-Discount).</summary>
    [Fact]
    public async Task AddLineAsync_Should_Apply_ModifierChargeAmount_Per_Unit_To_LineTotal()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var branch = await CreateBranchAsync();
            var product = await CreateProductAsync(price: 100m);
            var productId = (await _productVariantRepository.GetAsync(product.Id)).ProductId;
            var (_, option) = await CreateModifierGroupWithOptionAsync(productId, branch.Id, isRequired: false, ModifierSelectionType.Multi, extraCharge: 10m);

            var order = await _orderManager.CreateOrderAsync(branch.Id);
            var line = await _orderManager.AddLineAsync(order, product.Id, quantity: 2, new List<Guid> { option.Id });

            line.ModifierChargeAmount.ShouldBe(10m);
            line.SelectedModifiers.Count.ShouldBe(1);
            line.SelectedModifiers[0].Name.ShouldBe("Test Option");
            line.SelectedModifiers[0].ExtraCharge.ShouldBe(10m);
            line.LineTotal.ShouldBe(220m); // 2 * (100 + 10)
        });
    }

    /// <summary>
    /// Aynı opsiyonun listede iki kez gelmesi "x2" DEĞİL: ek ücret iki kez toplanırken stok
    /// tarafı (ProductConsumptionResolver) kümeyle çalıştığı için bir kez düşerdi. Multi grupta
    /// bile reddedilir - adet istenirse ayrı bir alanla modellenmeli.
    /// </summary>
    [Fact]
    public async Task AddLineAsync_Should_Throw_When_Same_Option_Selected_Twice_In_Multi_Group()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var branch = await CreateBranchAsync();
            var product = await CreateProductAsync(price: 100m);
            var productId = (await _productVariantRepository.GetAsync(product.Id)).ProductId;
            var (_, option) = await CreateModifierGroupWithOptionAsync(productId, branch.Id, isRequired: false, ModifierSelectionType.Multi, extraCharge: 10m);

            var order = await _orderManager.CreateOrderAsync(branch.Id);

            var exception = await Assert.ThrowsAsync<BusinessException>(async () =>
                await _orderManager.AddLineAsync(order, product.Id, quantity: 1, new List<Guid> { option.Id, option.Id }));

            exception.Code.ShouldBe(OrderErrorCodes.DuplicateModifierOptionSelected);
        });
    }

    /// <summary>
    /// Kopya, grup doğrulamasından ÖNCE elenmeli: selectedInGroup TEKİL opsiyon saydığı için
    /// Single bir grupta [A, A] eskiden doğrulamayı geçiyor ve ek ücreti ikiye katlıyordu.
    /// </summary>
    [Fact]
    public async Task AddLineAsync_Should_Throw_When_Same_Option_Selected_Twice_In_SingleSelect_Group()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var branch = await CreateBranchAsync();
            var product = await CreateProductAsync(price: 100m);
            var productId = (await _productVariantRepository.GetAsync(product.Id)).ProductId;
            var (_, option) = await CreateModifierGroupWithOptionAsync(productId, branch.Id, isRequired: false, ModifierSelectionType.Single, extraCharge: 10m);

            var order = await _orderManager.CreateOrderAsync(branch.Id);

            var exception = await Assert.ThrowsAsync<BusinessException>(async () =>
                await _orderManager.AddLineAsync(order, product.Id, quantity: 1, new List<Guid> { option.Id, option.Id }));

            exception.Code.ShouldBe(OrderErrorCodes.DuplicateModifierOptionSelected);
        });
    }

    /// <summary>bkz. REST-183b - fiyat/satış uygunluğu şubeye özel: AYNI opsiyon iki farklı şubede farklı davranmalı.</summary>
    [Fact]
    public async Task AddLineAsync_Should_Use_Selected_Branch_Price_And_Reject_When_Not_Available_In_Other_Branch()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var branchA = await CreateBranchAsync("00001");
            var branchB = await CreateBranchAsync("00002");
            var product = await CreateProductAsync(price: 100m);
            var productId = (await _productVariantRepository.GetAsync(product.Id)).ProductId;

            var (_, option) = await CreateModifierGroupWithOptionAsync(productId, branchA.Id, isRequired: false, ModifierSelectionType.Multi, extraCharge: 10m);
            await CreateModifierOptionBranchSettingAsync(option.Id, branchB.Id, extraCharge: 25m, isAvailableForSale: false);

            var orderInBranchA = await _orderManager.CreateOrderAsync(branchA.Id);
            var lineInBranchA = await _orderManager.AddLineAsync(orderInBranchA, product.Id, quantity: 1, new List<Guid> { option.Id });
            lineInBranchA.ModifierChargeAmount.ShouldBe(10m);

            var orderInBranchB = await _orderManager.CreateOrderAsync(branchB.Id);
            var exception = await Assert.ThrowsAsync<BusinessException>(async () =>
                await _orderManager.AddLineAsync(orderInBranchB, product.Id, quantity: 1, new List<Guid> { option.Id }));

            exception.Code.ShouldBe(OrderErrorCodes.ModifierOptionInactive);
        });
    }

    #endregion

    #region Menü Geçerliliği (REST-184)

    private async Task<Menu> CreateMenuAsync(string code, Guid? organizationUnitId = null, SalesChannel? salesChannel = null, bool isActive = true)
    {
        var menu = new Menu(Guid.NewGuid(), $"Test Menu {code}", code);

        if (organizationUnitId.HasValue)
        {
            menu.SetOrganizationUnits(new[] { organizationUnitId.Value }, SimpleGuidGenerator.Instance);
        }

        if (salesChannel.HasValue)
        {
            menu.SetSalesChannels(new[] { salesChannel.Value });
        }

        if (!isActive)
        {
            menu.Deactivate();
        }

        await _menuRepository.InsertAsync(menu, autoSave: true);
        return menu;
    }

    private async Task AssignToMenuAsync(Guid menuId, Guid productVariantId)
    {
        await _menuItemRepository.InsertAsync(new MenuItem(Guid.NewGuid(), menuId, productVariantId), autoSave: true);
    }

    private static MenuDaysOfWeek AllDaysExcept(DayOfWeek day)
    {
        var dayFlag = day switch
        {
            DayOfWeek.Monday => MenuDaysOfWeek.Monday,
            DayOfWeek.Tuesday => MenuDaysOfWeek.Tuesday,
            DayOfWeek.Wednesday => MenuDaysOfWeek.Wednesday,
            DayOfWeek.Thursday => MenuDaysOfWeek.Thursday,
            DayOfWeek.Friday => MenuDaysOfWeek.Friday,
            DayOfWeek.Saturday => MenuDaysOfWeek.Saturday,
            DayOfWeek.Sunday => MenuDaysOfWeek.Sunday,
            _ => MenuDaysOfWeek.None
        };

        return MenuDaysOfWeek.All & ~dayFlag;
    }

    /// <summary>KRİTİK geriye-uyumluluk testi - REST-184 öncesi (menüsüz) tüm ürünler menüye atanana kadar satılamaz hale gelmemeli.</summary>
    [Fact]
    public async Task AddLineAsync_Should_Succeed_When_Variant_Not_Assigned_To_Any_Menu()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var branch = await CreateBranchAsync();
            var product = await CreateProductAsync(price: 50m);

            var order = await _orderManager.CreateOrderAsync(branch.Id);
            var line = await _orderManager.AddLineAsync(order, product.Id, quantity: 1);

            line.ShouldNotBeNull();
        });
    }

    [Fact]
    public async Task AddLineAsync_Should_Succeed_When_Variant_On_Currently_Valid_Menu()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var branch = await CreateBranchAsync();
            var product = await CreateProductAsync(price: 50m);
            var menu = await CreateMenuAsync("MENU-VALID");
            await AssignToMenuAsync(menu.Id, product.Id);

            var order = await _orderManager.CreateOrderAsync(branch.Id);
            var line = await _orderManager.AddLineAsync(order, product.Id, quantity: 1);

            line.ShouldNotBeNull();
        });
    }

    [Fact]
    public async Task AddLineAsync_Should_Throw_When_Only_Menu_Is_Inactive()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var branch = await CreateBranchAsync();
            var product = await CreateProductAsync(price: 50m);
            var menu = await CreateMenuAsync("MENU-INACTIVE", isActive: false);
            await AssignToMenuAsync(menu.Id, product.Id);

            var order = await _orderManager.CreateOrderAsync(branch.Id);

            var exception = await Assert.ThrowsAsync<BusinessException>(async () =>
                await _orderManager.AddLineAsync(order, product.Id, quantity: 1));

            exception.Code.ShouldBe(OrderErrorCodes.ProductNotAvailableOnActiveMenu);
        });
    }

    [Fact]
    public async Task AddLineAsync_Should_Throw_When_Today_Is_Not_An_Applicable_Day()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var branch = await CreateBranchAsync();
            var product = await CreateProductAsync(price: 50m);
            var menu = await CreateMenuAsync("MENU-WRONGDAY");
            menu.SetSchedule(null, null, AllDaysExcept(DateTime.Now.DayOfWeek));
            await _menuRepository.UpdateAsync(menu, autoSave: true);
            await AssignToMenuAsync(menu.Id, product.Id);

            var order = await _orderManager.CreateOrderAsync(branch.Id);

            var exception = await Assert.ThrowsAsync<BusinessException>(async () =>
                await _orderManager.AddLineAsync(order, product.Id, quantity: 1));

            exception.Code.ShouldBe(OrderErrorCodes.ProductNotAvailableOnActiveMenu);
        });
    }

    [Fact]
    public async Task AddLineAsync_Should_Throw_When_Outside_Time_Window()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var branch = await CreateBranchAsync();
            var product = await CreateProductAsync(price: 50m);
            var menu = await CreateMenuAsync("MENU-WRONGTIME");

            // Şimdiden 2 saat önceki 1 dakikalık dar bir pencere - "şimdi" bu pencerenin dışında.
            var pastStart = TimeOnly.FromDateTime(DateTime.Now.AddHours(-2));
            var pastEnd = pastStart.AddMinutes(1);
            menu.SetSchedule(pastStart, pastEnd, MenuDaysOfWeek.All);
            await _menuRepository.UpdateAsync(menu, autoSave: true);
            await AssignToMenuAsync(menu.Id, product.Id);

            var order = await _orderManager.CreateOrderAsync(branch.Id);

            var exception = await Assert.ThrowsAsync<BusinessException>(async () =>
                await _orderManager.AddLineAsync(order, product.Id, quantity: 1));

            exception.Code.ShouldBe(OrderErrorCodes.ProductNotAvailableOnActiveMenu);
        });
    }

    [Fact]
    public async Task AddLineAsync_Should_Throw_When_Wrong_Branch()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var branch = await CreateBranchAsync();
            var otherBranch = await CreateBranchAsync("00002");
            var product = await CreateProductAsync(price: 50m);
            var menu = await CreateMenuAsync("MENU-WRONGBRANCH", organizationUnitId: otherBranch.Id);
            await AssignToMenuAsync(menu.Id, product.Id);

            var order = await _orderManager.CreateOrderAsync(branch.Id);

            var exception = await Assert.ThrowsAsync<BusinessException>(async () =>
                await _orderManager.AddLineAsync(order, product.Id, quantity: 1));

            exception.Code.ShouldBe(OrderErrorCodes.ProductNotAvailableOnActiveMenu);
        });
    }

    [Fact]
    public async Task AddLineAsync_Should_Throw_When_Wrong_Channel()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var branch = await CreateBranchAsync();
            var product = await CreateProductAsync(price: 50m);
            var menu = await CreateMenuAsync("MENU-WRONGCHANNEL", salesChannel: SalesChannel.OnlinePlatform);
            await AssignToMenuAsync(menu.Id, product.Id);

            // Varsayılan sipariş kanalı SalesChannel.InStore (CreateOrderAsync varsayılanı)
            var order = await _orderManager.CreateOrderAsync(branch.Id);

            var exception = await Assert.ThrowsAsync<BusinessException>(async () =>
                await _orderManager.AddLineAsync(order, product.Id, quantity: 1));

            exception.Code.ShouldBe(OrderErrorCodes.ProductNotAvailableOnActiveMenu);
        });
    }

    [Fact]
    public async Task AddLineAsync_Should_Succeed_When_Any_Of_Multiple_Assigned_Menus_Is_Valid()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var branch = await CreateBranchAsync();
            var otherBranch = await CreateBranchAsync("00002");
            var product = await CreateProductAsync(price: 50m);

            var invalidMenu = await CreateMenuAsync("MENU-MULTI-INVALID", organizationUnitId: otherBranch.Id);
            var validMenu = await CreateMenuAsync("MENU-MULTI-VALID");
            await AssignToMenuAsync(invalidMenu.Id, product.Id);
            await AssignToMenuAsync(validMenu.Id, product.Id);

            var order = await _orderManager.CreateOrderAsync(branch.Id);
            var line = await _orderManager.AddLineAsync(order, product.Id, quantity: 1);

            line.ShouldNotBeNull();
        });
    }

    #endregion

    #region Kampanya İndirimleri (REST-185)

    private async Task<Campaign> CreateCampaignAsync(
        string code,
        CampaignDiscountType discountType,
        decimal discountValue,
        Guid? organizationUnitId = null,
        SalesChannel? salesChannel = null,
        IEnumerable<Guid>? productVariantIds = null,
        IEnumerable<Guid>? categoryIds = null,
        bool isActive = true)
    {
        var campaign = new Campaign(Guid.NewGuid(), $"Test Campaign {code}", code, discountType, discountValue);

        if (organizationUnitId.HasValue)
        {
            campaign.SetOrganizationUnits(new[] { organizationUnitId.Value }, SimpleGuidGenerator.Instance);
        }

        if (salesChannel.HasValue)
        {
            campaign.SetSalesChannels(new[] { salesChannel.Value });
        }

        if (productVariantIds != null)
        {
            campaign.SetProductVariants(productVariantIds, SimpleGuidGenerator.Instance);
        }

        if (categoryIds != null)
        {
            campaign.SetCategories(categoryIds, SimpleGuidGenerator.Instance);
        }

        if (!isActive)
        {
            campaign.Deactivate();
        }

        await _campaignRepository.InsertAsync(campaign, autoSave: true);
        return campaign;
    }

    /// <summary>bkz. CreateProductAsync - AYNI desen, ama CategoryId çağıran tarafça kontrol edilebilir (kategori-geneli kampanya testleri için).</summary>
    private async Task<ProductVariant> CreateProductInCategoryAsync(Guid categoryId, decimal price)
    {
        var product = new Product(
            Guid.NewGuid(),
            $"Product-{Guid.NewGuid():N}",
            $"SKU-{Guid.NewGuid():N}".Substring(0, 15),
            categoryId);
        await _productRepository.InsertAsync(product, autoSave: true);

        var variant = new ProductVariant(
            Guid.NewGuid(),
            product.Id,
            name: null,
            code: $"VAR-{Guid.NewGuid():N}".Substring(0, 15),
            price: price,
            unit: "adet",
            currency: "TRY",
            isDefault: true);

        return await _productVariantRepository.InsertAsync(variant, autoSave: true);
    }

    [Fact]
    public async Task RecalculateCampaignDiscountsAsync_Should_Apply_Single_Applicable_Campaign_To_Matching_Line()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var branch = await CreateBranchAsync();
            var variant = await CreateProductAsync(price: 100m);
            var campaign = await CreateCampaignAsync(
                "CAMP-SINGLE", CampaignDiscountType.Percentage, 20m, productVariantIds: new[] { variant.Id });

            var order = await _orderManager.CreateOrderAsync(branch.Id);
            var line = await _orderManager.AddLineAsync(order, variant.Id, quantity: 1);

            await _orderManager.RecalculateCampaignDiscountsAsync(order);

            line.DiscountAmount.ShouldBe(20m);
            line.CampaignId.ShouldBe(campaign.Id);
        });
    }

    [Fact]
    public async Task RecalculateCampaignDiscountsAsync_Should_Pick_Best_Of_Multiple_Applicable_Campaigns()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var branch = await CreateBranchAsync();
            var (variant, product, category) = await CreateProductWithCategoryAsync(); // price 50m
            var worseCampaign = await CreateCampaignAsync(
                "CAMP-WORSE", CampaignDiscountType.Percentage, 10m, categoryIds: new[] { category.Id });
            var betterCampaign = await CreateCampaignAsync(
                "CAMP-BETTER", CampaignDiscountType.Percentage, 20m, productVariantIds: new[] { variant.Id });

            var order = await _orderManager.CreateOrderAsync(branch.Id);
            var line = await _orderManager.AddLineAsync(order, variant.Id, quantity: 1);

            await _orderManager.RecalculateCampaignDiscountsAsync(order);

            line.DiscountAmount.ShouldBe(10m); // 50 * %20
            line.CampaignId.ShouldBe(betterCampaign.Id);
        });
    }

    [Fact]
    public async Task RecalculateCampaignDiscountsAsync_Should_Apply_To_Newly_Added_Line_Not_Present_At_First_Call()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var branch = await CreateBranchAsync();
            var variant1 = await CreateProductAsync(price: 100m);
            var variant2 = await CreateProductAsync(price: 200m);
            await CreateCampaignAsync("CAMP-UNRESTRICTED", CampaignDiscountType.Percentage, 10m);

            var order = await _orderManager.CreateOrderAsync(branch.Id);
            await _orderRepository.InsertAsync(order, autoSave: true);
            var line1 = await _orderManager.AddLineAsync(order, variant1.Id, quantity: 1);
            await _orderManager.RecalculateCampaignDiscountsAsync(order);
            await _orderRepository.UpdateAsync(order, autoSave: true); // bkz. OrderLine.Id DB tarafından üretilir - satır kalıcılaşmadan Id=0 kalır (gerçek OrderAppService akışıyla AYNI: her AddLineAsync sonrası kaydedilir)
            line1.DiscountAmount.ShouldBe(10m);

            var line2 = await _orderManager.AddLineAsync(order, variant2.Id, quantity: 1);
            await _orderManager.RecalculateCampaignDiscountsAsync(order);

            line1.DiscountAmount.ShouldBe(10m);
            line2.DiscountAmount.ShouldBe(20m);
        });
    }

    [Fact]
    public async Task RecalculateCampaignDiscountsAsync_Should_Preserve_Terminal_Lines_Discount_But_Exclude_Them_Going_Forward()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var branch = await CreateBranchAsync();
            var variant1 = await CreateProductAsync(price: 100m);
            var variant2 = await CreateProductAsync(price: 100m);
            await CreateCampaignAsync("CAMP-VOID", CampaignDiscountType.Percentage, 10m);

            var order = await _orderManager.CreateOrderAsync(branch.Id);
            await _orderRepository.InsertAsync(order, autoSave: true);
            var line1 = await _orderManager.AddLineAsync(order, variant1.Id, quantity: 1);
            await _orderRepository.UpdateAsync(order, autoSave: true); // bkz. OrderLine.Id DB tarafından üretilir - kalıcılaşmadan Id=0 kalır
            var line2 = await _orderManager.AddLineAsync(order, variant2.Id, quantity: 1);
            await _orderManager.RecalculateCampaignDiscountsAsync(order);

            line1.DiscountAmount.ShouldBe(10m);
            line2.DiscountAmount.ShouldBe(10m);

            _orderManager.VoidLine(order, line1.Id);
            await _orderManager.RecalculateCampaignDiscountsAsync(order);

            line1.Status.ShouldBe(OrderLineStatus.Voided);
            line1.DiscountAmount.ShouldBe(10m); // bkz. REST-204 - terminal satırda korunur
            line2.DiscountAmount.ShouldBe(10m); // hâlâ uygun, korunmaya devam eder
        });
    }

    [Fact]
    public async Task RecalculateCampaignDiscountsAsync_Should_Skip_Silently_When_Payment_Already_Received()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var branch = await CreateBranchAsync();
            var variant = await CreateProductAsync(price: 100m);
            await CreateCampaignAsync("CAMP-PAID", CampaignDiscountType.Percentage, 10m);

            var order = await _orderManager.CreateOrderAsync(branch.Id);
            var line = await _orderManager.AddLineAsync(order, variant.Id, quantity: 1);
            order.FireLines(new[] { line }, DateTime.Now);
            order.MarkLineReady(line);
            order.MarkLineDelivered(line);
            order.AddPayment(PaymentType.Cash, 100m, tip: 0, DateTime.Now);

            await Should.NotThrowAsync(() => _orderManager.RecalculateCampaignDiscountsAsync(order));

            line.DiscountAmount.ShouldBe(0m);
        });
    }

    [Fact]
    public async Task RecalculateCampaignDiscountsAsync_Should_Distribute_Category_Wide_FixedAmount_Campaign_Proportionally_Across_Matching_Lines()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var branch = await CreateBranchAsync();
            var categoryId = Guid.NewGuid();
            var variant1 = await CreateProductInCategoryAsync(categoryId, price: 100m);
            var variant2 = await CreateProductInCategoryAsync(categoryId, price: 50m);
            await CreateCampaignAsync(
                "CAMP-POOL", CampaignDiscountType.FixedAmount, 30m, categoryIds: new[] { categoryId });

            var order = await _orderManager.CreateOrderAsync(branch.Id);
            await _orderRepository.InsertAsync(order, autoSave: true);
            var line1 = await _orderManager.AddLineAsync(order, variant1.Id, quantity: 1);
            await _orderRepository.UpdateAsync(order, autoSave: true); // bkz. OrderLine.Id DB tarafından üretilir - kalıcılaşmadan Id=0 kalır
            var line2 = await _orderManager.AddLineAsync(order, variant2.Id, quantity: 1);

            await _orderManager.RecalculateCampaignDiscountsAsync(order);

            line1.DiscountAmount.ShouldBe(20m); // 30 * 100/150
            line2.DiscountAmount.ShouldBe(10m); // 30 * 50/150
        });
    }

    /// <summary>bkz. REST-185 ticket senaryosu - "sadece Büyük boy %20" (varyant-scope) vs "tüm Pizzalar %10" (kategori-scope), her satır için BAĞIMSIZ en iyi seçim.</summary>
    [Fact]
    public async Task RecalculateCampaignDiscountsAsync_Should_Choose_Best_Campaign_Independently_Per_Line()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var branch = await CreateBranchAsync();
            var categoryId = Guid.NewGuid();
            var smallVariant = await CreateProductInCategoryAsync(categoryId, price: 80m);
            var largeVariant = await CreateProductInCategoryAsync(categoryId, price: 120m);

            var categoryCampaign = await CreateCampaignAsync(
                "CAMP-ALLPIZZAS", CampaignDiscountType.Percentage, 10m, categoryIds: new[] { categoryId });
            var variantCampaign = await CreateCampaignAsync(
                "CAMP-LARGEONLY", CampaignDiscountType.Percentage, 20m, productVariantIds: new[] { largeVariant.Id });

            var order = await _orderManager.CreateOrderAsync(branch.Id);
            await _orderRepository.InsertAsync(order, autoSave: true);
            var smallLine = await _orderManager.AddLineAsync(order, smallVariant.Id, quantity: 1);
            await _orderRepository.UpdateAsync(order, autoSave: true); // bkz. OrderLine.Id DB tarafından üretilir - kalıcılaşmadan Id=0 kalır
            var largeLine = await _orderManager.AddLineAsync(order, largeVariant.Id, quantity: 1);

            await _orderManager.RecalculateCampaignDiscountsAsync(order);

            smallLine.DiscountAmount.ShouldBe(8m); // yalnızca kategori kampanyası uygun: 80 * %10
            smallLine.CampaignId.ShouldBe(categoryCampaign.Id);

            largeLine.DiscountAmount.ShouldBe(24m); // ikisi de uygun, en iyisi kazanır: 120 * %20
            largeLine.CampaignId.ShouldBe(variantCampaign.Id);
        });
    }

    [Fact]
    public async Task RecalculateCampaignDiscountsAsync_Should_Not_Apply_Campaign_Scoped_To_A_Different_Branch()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var branch = await CreateBranchAsync();
            var otherBranch = await CreateBranchAsync("00002");
            var variant = await CreateProductAsync(price: 100m);
            await CreateCampaignAsync(
                "CAMP-WRONGBRANCH", CampaignDiscountType.Percentage, 10m, organizationUnitId: otherBranch.Id);

            var order = await _orderManager.CreateOrderAsync(branch.Id);
            var line = await _orderManager.AddLineAsync(order, variant.Id, quantity: 1);

            await _orderManager.RecalculateCampaignDiscountsAsync(order);

            line.DiscountAmount.ShouldBe(0m);
        });
    }

    [Fact]
    public async Task RecalculateCampaignDiscountsAsync_Should_Not_Apply_Campaign_Scoped_To_A_Different_Channel()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var branch = await CreateBranchAsync();
            var variant = await CreateProductAsync(price: 100m);
            await CreateCampaignAsync(
                "CAMP-WRONGCHANNEL", CampaignDiscountType.Percentage, 10m, salesChannel: SalesChannel.OnlinePlatform);

            // Varsayılan sipariş kanalı SalesChannel.InStore (CreateOrderAsync varsayılanı)
            var order = await _orderManager.CreateOrderAsync(branch.Id);
            var line = await _orderManager.AddLineAsync(order, variant.Id, quantity: 1);

            await _orderManager.RecalculateCampaignDiscountsAsync(order);

            line.DiscountAmount.ShouldBe(0m);
        });
    }

    [Fact]
    public async Task RecalculateCampaignDiscountsAsync_Should_Not_Apply_Campaign_Outside_Time_Window()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var branch = await CreateBranchAsync();
            var variant = await CreateProductAsync(price: 100m);
            var campaign = await CreateCampaignAsync("CAMP-WRONGTIME", CampaignDiscountType.Percentage, 10m);

            // Şimdiden 2 saat önceki 1 dakikalık dar bir pencere - "şimdi" bu pencerenin dışında.
            var pastStart = TimeOnly.FromDateTime(DateTime.Now.AddHours(-2));
            var pastEnd = pastStart.AddMinutes(1);
            campaign.SetSchedule(pastStart, pastEnd, MenuDaysOfWeek.All, null, null);
            await _campaignRepository.UpdateAsync(campaign, autoSave: true);

            var order = await _orderManager.CreateOrderAsync(branch.Id);
            var line = await _orderManager.AddLineAsync(order, variant.Id, quantity: 1);

            await _orderManager.RecalculateCampaignDiscountsAsync(order);

            line.DiscountAmount.ShouldBe(0m);
        });
    }

    #endregion

    #region Şube dondurulduğunda satış engeli (REST-210)

    [Fact]
    public async Task CreateOrderAsync_Should_Throw_When_Branch_Is_Frozen()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var branch = await CreateBranchAsync("00201");
            await _branchOperationStateManager.FreezeAsync(branch.Id, BranchFreezeReason.StockCount, referenceId: null, Guid.NewGuid());

            var exception = await Assert.ThrowsAsync<BusinessException>(async () =>
            {
                await _orderManager.CreateOrderAsync(branch.Id);
            });

            exception.Code.ShouldBe("Shared:BranchOperation:StockFrozen");
        });
    }

    [Fact]
    public async Task AddLineAsync_Should_Throw_When_Branch_Is_Frozen()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var branch = await CreateBranchAsync("00202");
            var product = await CreateProductAsync();
            var order = await _orderManager.CreateOrderAsync(branch.Id);

            await _branchOperationStateManager.FreezeAsync(branch.Id, BranchFreezeReason.StockCount, referenceId: null, Guid.NewGuid());

            var exception = await Assert.ThrowsAsync<BusinessException>(async () =>
            {
                await _orderManager.AddLineAsync(order, product.Id, quantity: 1);
            });

            exception.Code.ShouldBe("Shared:BranchOperation:StockFrozen");
        });
    }

    [Fact]
    public async Task FireLinesAsync_Should_Throw_When_Branch_Is_Frozen()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var branch = await CreateBranchAsync("00203");
            var product = await CreateProductAsync();
            var order = await _orderManager.CreateOrderAsync(branch.Id);
            var line = await _orderManager.AddLineAsync(order, product.Id, quantity: 1);

            await _branchOperationStateManager.FreezeAsync(branch.Id, BranchFreezeReason.StockCount, referenceId: null, Guid.NewGuid());

            var exception = await Assert.ThrowsAsync<BusinessException>(async () =>
            {
                await _orderManager.FireLinesAsync(order, new[] { line.Id });
            });

            exception.Code.ShouldBe("Shared:BranchOperation:StockFrozen");
        });
    }

    [Fact]
    public async Task DeliverLinesDirectlyAsync_Should_Throw_When_Branch_Is_Frozen()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var branch = await CreateBranchAsync("00204");
            var product = await CreateProductAsync();
            var order = await _orderManager.CreateOrderAsync(branch.Id);
            var line = await _orderManager.AddLineAsync(order, product.Id, quantity: 1);

            await _branchOperationStateManager.FreezeAsync(branch.Id, BranchFreezeReason.StockCount, referenceId: null, Guid.NewGuid());

            var exception = await Assert.ThrowsAsync<BusinessException>(async () =>
            {
                await _orderManager.DeliverLinesDirectlyAsync(order, new[] { line.Id });
            });

            exception.Code.ShouldBe("Shared:BranchOperation:StockFrozen");
        });
    }

    /// <summary>bkz. REST-210 kabul kriteri - ödeme/kapatma stoğa dokunmadığından donmuş şubede de çalışmalı.</summary>
    [Fact]
    public async Task CloseOrderAsync_Should_Succeed_When_Branch_Is_Frozen()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var branch = await CreateBranchAsync("00205");
            var product = await CreateProductAsync(price: 10m);
            var order = await _orderManager.CreateOrderAsync(branch.Id, ServiceType.Takeaway);
            var line = await _orderManager.AddLineAsync(order, product.Id, quantity: 1);

            // Fulfillment (Fire/Ready/Delivered) donmadan ÖNCE tamamlanır - Close() bunu şart
            // koşuyor ve zaten Fire, guard'a tabi (bu testte donmuş şubede Close/Payment'ın
            // engellenmediğini doğruluyoruz, Fire'ın engellendiğini değil - o ayrı testte var).
            await _orderManager.FireLinesAsync(order, new[] { line.Id });
            _orderManager.MarkLinesReady(order, new[] { line.Id });
            _orderManager.MarkLinesDelivered(order, new[] { line.Id });

            await _branchOperationStateManager.FreezeAsync(branch.Id, BranchFreezeReason.StockCount, referenceId: null, Guid.NewGuid());

            order.AddPayment(PaymentType.Cash, 10m, tip: 0m, DateTime.Now);

            var exception = await Record.ExceptionAsync(async () =>
            {
                await _orderManager.CloseOrderAsync(order);
            });

            exception.ShouldBeNull();
            order.Status.ShouldBe(OrderStatus.Closed);
        });
    }

    /// <summary>bkz. REST-229 - MarkLinesReady/MarkLinesDelivered artık ReadyAt/DeliveredAt damgalıyor.</summary>
    [Fact]
    public async Task MarkLinesReady_Then_MarkLinesDelivered_Should_Stamp_ReadyAt_And_DeliveredAt()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var branch = await CreateBranchAsync("00206");
            var product = await CreateProductAsync();
            var order = await _orderManager.CreateOrderAsync(branch.Id);
            var line = await _orderManager.AddLineAsync(order, product.Id, quantity: 1);
            await _orderManager.FireLinesAsync(order, new[] { line.Id });

            var beforeReady = DateTime.Now;
            _orderManager.MarkLinesReady(order, new[] { line.Id });
            var afterReady = DateTime.Now;

            line.ReadyAt.ShouldNotBeNull();
            line.ReadyAt!.Value.ShouldBeInRange(beforeReady.AddSeconds(-1), afterReady.AddSeconds(1));
            line.DeliveredAt.ShouldBeNull();

            var beforeDelivered = DateTime.Now;
            _orderManager.MarkLinesDelivered(order, new[] { line.Id });
            var afterDelivered = DateTime.Now;

            line.DeliveredAt.ShouldNotBeNull();
            line.DeliveredAt!.Value.ShouldBeInRange(beforeDelivered.AddSeconds(-1), afterDelivered.AddSeconds(1));
            line.DeliveredAt!.Value.ShouldBeGreaterThanOrEqualTo(line.ReadyAt!.Value);
        });
    }

    /// <summary>bkz. REST-229 - DeliverLinesDirectlyAsync (mutfak atlanan yol) DeliveredAt'i damgalar ama ReadyAt'i HİÇ doldurmaz.</summary>
    [Fact]
    public async Task DeliverLinesDirectlyAsync_Should_Stamp_DeliveredAt_But_Not_ReadyAt()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var branch = await CreateBranchAsync("00207");
            var product = await CreateProductAsync();
            var order = await _orderManager.CreateOrderAsync(branch.Id);
            var line = await _orderManager.AddLineAsync(order, product.Id, quantity: 1);

            await _orderManager.DeliverLinesDirectlyAsync(order, new[] { line.Id });

            line.DeliveredAt.ShouldNotBeNull();
            line.ReadyAt.ShouldBeNull();
        });
    }

    #endregion
}
