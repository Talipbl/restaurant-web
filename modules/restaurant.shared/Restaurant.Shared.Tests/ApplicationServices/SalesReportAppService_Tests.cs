using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using Restaurant.Order.Dtos;
using Restaurant.Order.Services;
using Restaurant.Products.Dtos;
using Restaurant.Products.Services;
using Restaurant.Shared.Data;
using Restaurant.Shared.Dtos;
using Restaurant.Shared.Organizations;
using Restaurant.Shared.Tests.Fakes;
using Shouldly;
using Xunit;

namespace Restaurant.Shared.Tests.ApplicationServices;

/// <summary>bkz. REST-222 - günlük satış raporu: varyant/departman/kategori/servis tipi/kanal/modifier kırılımı ve kombo bileşen dağılımı.</summary>
public class SalesReportAppService_Tests : SharedIntegrationTestBase
{
    private readonly ISalesReportAppService _salesReportAppService;
    private readonly ICurrentOrganizationUnit _currentOu;
    private readonly FakeOrderAppService _fakeOrderAppService;
    private readonly FakeProductCategoryAppService _fakeProductCategoryAppService;
    private readonly FakeProductVariantsAppService _fakeProductVariantsAppService;

    public SalesReportAppService_Tests()
    {
        _salesReportAppService = GetRequiredService<ISalesReportAppService>();
        _currentOu = GetRequiredService<ICurrentOrganizationUnit>();
        _fakeOrderAppService = (FakeOrderAppService)GetRequiredService<IOrderAppService>();
        _fakeProductCategoryAppService = (FakeProductCategoryAppService)GetRequiredService<IProductCategoryAppService>();
        _fakeProductVariantsAppService = (FakeProductVariantsAppService)GetRequiredService<IProductVariantsAppService>();
    }

    [Fact]
    public async Task GetAsync_Should_Break_Down_Sold_Lines_By_All_Five_Axes_And_Track_Comp_Waste_Voided_Separately()
    {
        var ouId = Guid.NewGuid();
        var variantId = Guid.NewGuid();
        var categoryId = Guid.NewGuid();

        _fakeProductCategoryAppService.SetVariantCategory(variantId, categoryId, "İçecekler");
        // bkz. REST-218 - departman atanmamış varyant senaryosu, department fake'te BİLEREK set edilmiyor.

        _fakeOrderAppService.SetBusinessDayLineSales(ouId, new BusinessDayLineSalesDto
        {
            Lines =
            {
                new OrderLineSaleFactDto { ProductVariantId = variantId, ProductVariantName = "Kola", Quantity = 3, GrossAmount = 300m, NetExcludingVatAmount = 250m, ServiceType = 1, SalesChannel = 1, Category = "Sold" },
                new OrderLineSaleFactDto { ProductVariantId = variantId, ProductVariantName = "Kola", Quantity = 1, GrossAmount = 100m, NetExcludingVatAmount = 0m, ServiceType = 1, SalesChannel = 1, Category = "Comp" },
                new OrderLineSaleFactDto { ProductVariantId = variantId, ProductVariantName = "Kola", Quantity = 2, GrossAmount = 200m, NetExcludingVatAmount = 0m, ServiceType = 2, SalesChannel = 2, Category = "Waste" },
                new OrderLineSaleFactDto { ProductVariantId = variantId, ProductVariantName = "Kola", Quantity = 1, GrossAmount = 100m, NetExcludingVatAmount = 0m, ServiceType = 1, SalesChannel = 1, Category = "Voided" }
            }
        });

        await WithUnitOfWorkAsync(async () =>
        {
            _currentOu.Change(ouId);

            var report = await _salesReportAppService.GetAsync(new GetSalesReportInput
            {
                OrganizationUnitId = ouId,
                FromBusinessDate = new DateOnly(2026, 8, 23),
                ToBusinessDate = new DateOnly(2026, 8, 23)
            });

            var variant = report.ByVariant.Single();
            variant.ProductVariantId.ShouldBe(variantId);
            variant.Amounts.SoldQuantity.ShouldBe(3m);
            variant.Amounts.GrossAmount.ShouldBe(300m);
            variant.Amounts.NetExcludingVatAmount.ShouldBe(250m);
            variant.Amounts.CompQuantity.ShouldBe(1m);
            variant.Amounts.WasteQuantity.ShouldBe(2m);
            variant.Amounts.VoidedQuantity.ShouldBe(1m);

            // bkz. REST-218 - departmanı olmayan varyant "atanmamış" grubunda toplanır, sessizce elenmez.
            var department = report.ByDepartment.Single();
            department.DepartmentId.ShouldBeNull();
            department.Amounts.SoldQuantity.ShouldBe(3m);

            var category = report.ByCategory.Single();
            category.CategoryId.ShouldBe(categoryId);
            category.CategoryName.ShouldBe("İçecekler");
            category.Amounts.SoldQuantity.ShouldBe(3m);

            // Servis tipi/kanal EKSENLERİ farklı - Sold satırın ServiceType=1/SalesChannel=1'i,
            // Waste satırın ServiceType=2/SalesChannel=2'sinden bağımsız izlenmeli.
            report.ByServiceType.Single(s => s.ServiceType == 1).Amounts.SoldQuantity.ShouldBe(3m);
            report.ByServiceType.Single(s => s.ServiceType == 2).Amounts.WasteQuantity.ShouldBe(2m);
            report.BySalesChannel.Single(c => c.SalesChannel == 1).Amounts.SoldQuantity.ShouldBe(3m);
        });
    }

    [Fact]
    public async Task GetAsync_Should_Rank_Modifiers_By_Selected_Quantity()
    {
        var ouId = Guid.NewGuid();
        var extraCheeseId = Guid.NewGuid();
        var extraSauceId = Guid.NewGuid();

        _fakeOrderAppService.SetBusinessDayLineSales(ouId, new BusinessDayLineSalesDto
        {
            ModifierSelections =
            {
                new ModifierSaleFactDto { ModifierOptionId = extraCheeseId, ModifierGroupId = Guid.NewGuid(), Name = "Ekstra Peynir", Quantity = 5 },
                new ModifierSaleFactDto { ModifierOptionId = extraCheeseId, ModifierGroupId = Guid.NewGuid(), Name = "Ekstra Peynir", Quantity = 3 },
                new ModifierSaleFactDto { ModifierOptionId = extraSauceId, ModifierGroupId = Guid.NewGuid(), Name = "Ekstra Sos", Quantity = 2 }
            }
        });

        await WithUnitOfWorkAsync(async () =>
        {
            _currentOu.Change(ouId);

            var report = await _salesReportAppService.GetAsync(new GetSalesReportInput
            {
                OrganizationUnitId = ouId,
                FromBusinessDate = new DateOnly(2026, 8, 23),
                ToBusinessDate = new DateOnly(2026, 8, 23)
            });

            report.TopModifiers.Count.ShouldBe(2);
            report.TopModifiers[0].ModifierOptionId.ShouldBe(extraCheeseId);
            report.TopModifiers[0].SelectedQuantity.ShouldBe(8m);
            report.TopModifiers[1].SelectedQuantity.ShouldBe(2m);
        });
    }

    [Fact]
    public async Task GetComboComponentBreakdownAsync_Should_Only_Return_Variants_With_Components()
    {
        var ouId = Guid.NewGuid();
        var comboVariantId = Guid.NewGuid();
        var simpleVariantId = Guid.NewGuid();
        var componentVariantId = Guid.NewGuid();

        _fakeOrderAppService.SetBusinessDayLineSales(ouId, new BusinessDayLineSalesDto
        {
            Lines =
            {
                new OrderLineSaleFactDto { ProductVariantId = comboVariantId, ProductVariantName = "Menü 1", Quantity = 4, GrossAmount = 400m, NetExcludingVatAmount = 400m, ServiceType = 1, SalesChannel = 1, Category = "Sold" },
                new OrderLineSaleFactDto { ProductVariantId = simpleVariantId, ProductVariantName = "Tekli Ürün", Quantity = 2, GrossAmount = 100m, NetExcludingVatAmount = 100m, ServiceType = 1, SalesChannel = 1, Category = "Sold" }
            }
        });

        _fakeProductVariantsAppService.SetComponents(comboVariantId, new List<ProductComponentDto>
        {
            new ProductComponentDto { ComponentProductVariantId = componentVariantId, ComponentProductVariantName = "Patates", Quantity = 1 }
        });
        // simpleVariantId için BİLEREK SetComponents çağrılmıyor - kombo DEĞİL.

        await WithUnitOfWorkAsync(async () =>
        {
            _currentOu.Change(ouId);

            var breakdown = await _salesReportAppService.GetComboComponentBreakdownAsync(new GetSalesReportInput
            {
                OrganizationUnitId = ouId,
                FromBusinessDate = new DateOnly(2026, 8, 23),
                ToBusinessDate = new DateOnly(2026, 8, 23)
            });

            var combo = breakdown.ShouldHaveSingleItem();
            combo.ComboVariantId.ShouldBe(comboVariantId);
            combo.ComboSoldQuantity.ShouldBe(4m);
            var component = combo.Components.Single();
            component.ComponentVariantId.ShouldBe(componentVariantId);
            component.TotalQuantity.ShouldBe(4m); // 4 kombo * 1 adet/kombo
        });
    }

    [Fact]
    public async Task ExportAsync_Should_Return_Csv_With_Section_Headers()
    {
        var ouId = Guid.NewGuid();
        var variantId = Guid.NewGuid();

        _fakeOrderAppService.SetBusinessDayLineSales(ouId, new BusinessDayLineSalesDto
        {
            Lines = { new OrderLineSaleFactDto { ProductVariantId = variantId, ProductVariantName = "Kola", Quantity = 1, GrossAmount = 100m, NetExcludingVatAmount = 90m, ServiceType = 1, SalesChannel = 1, Category = "Sold" } }
        });

        await WithUnitOfWorkAsync(async () =>
        {
            _currentOu.Change(ouId);

            var csvBytes = await _salesReportAppService.ExportAsync(new GetSalesReportInput
            {
                OrganizationUnitId = ouId,
                FromBusinessDate = new DateOnly(2026, 8, 23),
                ToBusinessDate = new DateOnly(2026, 8, 23)
            });

            var csv = Encoding.UTF8.GetString(csvBytes);
            csv.ShouldContain("== URUN VARYANTI ==");
            csv.ShouldContain("== DEPARTMAN ==");
            csv.ShouldContain("== KATEGORI ==");
            csv.ShouldContain("== SERVIS TIPI ==");
            csv.ShouldContain("== SATIS KANALI ==");
            csv.ShouldContain("Kola");
        });
    }
}
