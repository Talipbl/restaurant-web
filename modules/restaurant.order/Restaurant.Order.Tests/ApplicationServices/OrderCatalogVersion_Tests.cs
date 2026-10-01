using Restaurant.Order.Dtos;
using Restaurant.Order.Entities;
using Restaurant.Order.Services;
using Restaurant.Products.Entities;
using Restaurant.Shared.Data;
using Shouldly;
using System;
using System.Threading.Tasks;
using Volo.Abp;
using Volo.Abp.Domain.Repositories;
using Volo.Abp.Identity;
using Xunit;
using OrderEntity = Restaurant.Order.Entities.Order;
using OrganizationUnit = Volo.Abp.Identity.OrganizationUnit;

namespace Restaurant.Order.Tests.ApplicationServices;

/// <summary>
/// bkz. REST-296 dilim 3 - siparişin katalog sürümü damgası ve pasifleşen ürünün satışa
/// kapanması.
///
/// Bu testler BULUT tarafında koşuyor: burada katalog sürümü <c>null</c>'dır çünkü bulut
/// kataloğun kaynağıdır. Kutudaki gerçek sürüm sağlayıcısı Sync modülünün testlerinde.
/// </summary>
public class OrderCatalogVersion_Tests : OrderIntegrationTestBase
{
    private readonly IOrderAppService _orderAppService;
    private readonly IRepository<OrderEntity, Guid> _orderRepository;
    private readonly IRepository<Product, Guid> _productRepository;
    private readonly IRepository<ProductVariant, Guid> _productVariantRepository;
    private readonly IRepository<ProductOrganizationUnit, Guid> _productOrganizationUnitRepository;
    private readonly IRepository<OrganizationUnit, Guid> _organizationUnitRepository;
    private readonly ICurrentOrganizationUnit _currentOrganizationUnit;

    public OrderCatalogVersion_Tests()
    {
        _orderAppService = GetRequiredService<IOrderAppService>();
        _orderRepository = GetRequiredService<IRepository<OrderEntity, Guid>>();
        _productRepository = GetRequiredService<IRepository<Product, Guid>>();
        _productVariantRepository = GetRequiredService<IRepository<ProductVariant, Guid>>();
        _productOrganizationUnitRepository = GetRequiredService<IRepository<ProductOrganizationUnit, Guid>>();
        _organizationUnitRepository = GetRequiredService<IRepository<OrganizationUnit, Guid>>();
        _currentOrganizationUnit = GetRequiredService<ICurrentOrganizationUnit>();
    }

    /// <summary>
    /// Bulutta damga null kalır. Varsayılan sağlayıcının sessizce bir değer uydurması, "bu
    /// sipariş şu kopyayla fiyatlandı" ifadesini anlamsız kılardı.
    /// </summary>
    [Fact]
    public async Task Cloud_Orders_Should_Not_Carry_A_Catalog_Version()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var branch = await CreateBranchAsync();
            _currentOrganizationUnit.Change(branch.Id);
            await CreateSellableProductAsync(branch.Id, 25m);

            var dto = await _orderAppService.CreateAsync(new CreateOrderDto());

            var order = await _orderRepository.GetAsync(dto.Id);
            order.CatalogVersion.ShouldBeNull();
        });
    }

    /// <summary>Damga bir kez yazılır; ikinci kez damgalamak fiyatlama iddiasını geçersiz kılardı.</summary>
    [Fact]
    public void Stamping_Twice_Should_Be_Rejected()
    {
        var order = new OrderEntity(Guid.NewGuid(), Guid.NewGuid(), "00001-20260905-TEST");

        order.StampCatalogVersion(DateTime.Now);

        Assert.Throws<BusinessException>(() => order.StampCatalogVersion(DateTime.Now))
            .Code.ShouldBe(OrderErrorCodes.CatalogVersionAlreadyStamped);
    }

    /// <summary>Null damga da bir damgadır: kutuda hiç senkron olmamış hâl bu şekilde temsil edilir.</summary>
    [Fact]
    public void Stamping_Null_Should_Be_Allowed_Once()
    {
        var order = new OrderEntity(Guid.NewGuid(), Guid.NewGuid(), "00001-20260905-TEST");

        order.StampCatalogVersion(null);

        order.CatalogVersion.ShouldBeNull();
    }

    /* ========================================
     * PASİFLEŞME
     * ======================================== */

    /// <summary>
    /// Kabul kriteri: merkezde pasifleştirilen ürün YENİ satışa eklenemez. Şube uygunluğu hâlâ
    /// açık olsa bile: uygunluk "bu şube satıyor mu", aktiflik "bu ürün hâlâ satılıyor mu"dur.
    /// </summary>
    [Fact]
    public async Task Deactivated_Product_Should_Not_Be_Addable_To_A_New_Line()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var branch = await CreateBranchAsync();
            _currentOrganizationUnit.Change(branch.Id);
            var variant = await CreateSellableProductAsync(branch.Id, 25m);

            var order = await _orderAppService.CreateAsync(new CreateOrderDto());

            // Merkezde ürün pasifleşiyor.
            variant.Deactivate();
            await _productVariantRepository.UpdateAsync(variant, autoSave: true);

            var exception = await Assert.ThrowsAsync<BusinessException>(async () =>
                await _orderAppService.AddLineAsync(order.Id, new AddOrderLineDto
                {
                    ProductVariantId = variant.Id,
                    Quantity = 1
                }));

            exception.Code.ShouldBe(OrderErrorCodes.ProductIsNotActive);
        });
    }

    /// <summary>
    /// Kabul kriteri: pasifleşme AÇIK ADİSYONDAKİ satırı bozmaz. Masada duran hesabın satırı
    /// kaybolursa kasiyer tahsil edemez.
    /// </summary>
    [Fact]
    public async Task Deactivating_A_Product_Should_Not_Break_An_Open_Order_Line()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var branch = await CreateBranchAsync();
            _currentOrganizationUnit.Change(branch.Id);
            var variant = await CreateSellableProductAsync(branch.Id, 25m);

            var order = await _orderAppService.CreateAsync(new CreateOrderDto());
            await _orderAppService.AddLineAsync(order.Id, new AddOrderLineDto
            {
                ProductVariantId = variant.Id,
                Quantity = 2
            });

            variant.Deactivate();
            await _productVariantRepository.UpdateAsync(variant, autoSave: true);

            var reloaded = await _orderAppService.GetAsync(order.Id);

            reloaded.Lines.Count.ShouldBe(1);
            reloaded.Lines[0].Quantity.ShouldBe(2);
            reloaded.TotalAmount.ShouldBe(50m);
        });
    }

    /* ========================================
     * YARDIMCILAR
     * ======================================== */

    private async Task<OrganizationUnit> CreateBranchAsync(string code = "00001")
    {
        var branch = new OrganizationUnit(Guid.NewGuid(), "Test Branch");
        typeof(OrganizationUnit).GetProperty(nameof(OrganizationUnit.Code))!.SetValue(branch, code);
        return await _organizationUnitRepository.InsertAsync(branch, autoSave: true);
    }

    private async Task<ProductVariant> CreateSellableProductAsync(Guid organizationUnitId, decimal price)
    {
        var product = new Product(
            Guid.NewGuid(), $"Product-{Guid.NewGuid():N}", $"SKU-{Guid.NewGuid():N}"[..15], Guid.NewGuid());
        await _productRepository.InsertAsync(product, autoSave: true);

        var variant = new ProductVariant(
            Guid.NewGuid(), product.Id, name: null, code: $"VAR-{Guid.NewGuid():N}"[..15],
            price: price, unit: "adet", currency: "TRY", isDefault: true);
        await _productVariantRepository.InsertAsync(variant, autoSave: true);

        var link = new ProductOrganizationUnit(Guid.NewGuid(), variant.Id, organizationUnitId);
        link.Enable();
        await _productOrganizationUnitRepository.InsertAsync(link, autoSave: true);

        return variant;
    }
}
