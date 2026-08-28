using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using Restaurant.Order.Dtos;
using Restaurant.Order.Features;
using Restaurant.Order.Services;
using Restaurant.Products.Dtos;
using Restaurant.Products.Services;
using Restaurant.Shared.Data;
using Restaurant.Shared.Dtos;
using Restaurant.Shared.Organizations;
using Restaurant.Shared.Tests.Fakes;
using Shouldly;
using Volo.Abp;
using Volo.Abp.Features;
using Xunit;

namespace Restaurant.Shared.Tests.ApplicationServices;

/// <summary>bkz. REST-222 - günlük satış raporu: varyant/departman/kategori/servis tipi/kanal/modifier kırılımı ve kombo bileşen dağılımı.</summary>
public class SalesReportAppService_Tests : SharedIntegrationTestBase
{
    private readonly ISalesReportAppService _salesReportAppService;
    private readonly ICurrentOrganizationUnit _currentOu;
    private readonly FakeOrderReportAppService _fakeOrderReportAppService;
    private readonly FakeProductCategoryAppService _fakeProductCategoryAppService;
    private readonly FakeProductVariantsAppService _fakeProductVariantsAppService;
    private readonly FakeDepartmentAppService _fakeDepartmentAppService;
    private readonly FakeFeatureChecker _featureChecker;

    public SalesReportAppService_Tests()
    {
        _salesReportAppService = GetRequiredService<ISalesReportAppService>();
        _currentOu = GetRequiredService<ICurrentOrganizationUnit>();
        _fakeOrderReportAppService = (FakeOrderReportAppService)GetRequiredService<IOrderReportAppService>();
        _fakeProductCategoryAppService = (FakeProductCategoryAppService)GetRequiredService<IProductCategoryAppService>();
        _fakeProductVariantsAppService = (FakeProductVariantsAppService)GetRequiredService<IProductVariantsAppService>();
        _fakeDepartmentAppService = (FakeDepartmentAppService)GetRequiredService<IDepartmentAppService>();
        _featureChecker = (FakeFeatureChecker)GetRequiredService<IFeatureChecker>();
    }

    /// <summary>bkz. REST-263 kabul kriteri "Raporlar kapalı modülün verisini kısmen içermiyor - ya
    /// doğru sonuç ya açık ret" - Order feature kapalıyken GetAsync/GetComboComponentBreakdownAsync/
    /// ExportAsync (hepsi GetLineSalesAsync üzerinden) boş liste/genel hata yerine
    /// SharedErrorCodes.ReportRequiresDisabledModule fırlatmalı.</summary>
    [Fact]
    public async Task GetAsync_Should_Throw_ReportRequiresDisabledModule_When_Order_Feature_Disabled()
    {
        var ouId = Guid.NewGuid();
        _currentOu.Change(ouId);

        _featureChecker.SetEnabled(OrderFeatures.GroupName, false);
        try
        {
            await WithUnitOfWorkAsync(async () =>
            {
                var exception = await Should.ThrowAsync<BusinessException>(() => _salesReportAppService.GetAsync(new GetSalesReportInput
                {
                    OrganizationUnitId = ouId,
                    FromBusinessDate = new DateOnly(2026, 8, 23),
                    ToBusinessDate = new DateOnly(2026, 8, 23)
                }));

                exception.Code.ShouldBe(SharedErrorCodes.ReportRequiresDisabledModule);
                exception.Data["ModuleFeature"].ShouldBe("Order");
            });
        }
        finally
        {
            _featureChecker.SetEnabled(OrderFeatures.GroupName, true);
        }
    }

    /// <summary>bkz. GetAsync_Should_Throw_ReportRequiresDisabledModule_When_Order_Feature_Disabled İLE AYNI gerekçe, yoğunluk raporu ailesi için.</summary>
    [Fact]
    public async Task GetHourlyDensityReportAsync_Should_Throw_ReportRequiresDisabledModule_When_Order_Feature_Disabled()
    {
        var ouId = Guid.NewGuid();
        _currentOu.Change(ouId);

        _featureChecker.SetEnabled(OrderFeatures.GroupName, false);
        try
        {
            await WithUnitOfWorkAsync(async () =>
            {
                var exception = await Should.ThrowAsync<BusinessException>(() => _salesReportAppService.GetHourlyDensityReportAsync(new GetHourlyDensityReportInput
                {
                    OrganizationUnitId = ouId,
                    FromBusinessDate = new DateOnly(2026, 8, 23),
                    ToBusinessDate = new DateOnly(2026, 8, 23)
                }));

                exception.Code.ShouldBe(SharedErrorCodes.ReportRequiresDisabledModule);
            });
        }
        finally
        {
            _featureChecker.SetEnabled(OrderFeatures.GroupName, true);
        }
    }

    /// <summary>bkz. SalesReportAppService.ComputeBusinessDayRangeAsync İLE AYNI formül - test double'ının TAM aralık eşleşmesi arayan SetHourlyDensityFacts'i için gerekli (varsayılan gün başlangıcı 06:00).</summary>
    private static (DateTime From, DateTime To) ComputeExpectedRange(DateOnly fromBusinessDate, DateOnly toBusinessDate, int dayStartHour = 6)
    {
        var from = fromBusinessDate.ToDateTime(TimeOnly.MinValue).AddHours(dayStartHour);
        var to = toBusinessDate.AddDays(1).ToDateTime(TimeOnly.MinValue).AddHours(dayStartHour);
        return (from, to);
    }

    /// <summary>bkz. REST-263 kabul kriteri "veri kaybolmadı - modül yeniden açıldığında rapor tekrar
    /// erişilebilir olacak" - Order feature kapatılıp AÇILDIĞINDA, önceden var olan satış verisi
    /// SESSİZCE silinmemiş/bozulmamış, aynen erişilebilir olmalı (FakeOrderReportAppService/
    /// OrderReportQueryService hattı, aradaki feature toggle'dan BAĞIMSIZ, gerçek/sahte veri deposunu
    /// hiç DOKUNMAZ - bu test o varsayımı açıkça doğrular).</summary>
    [Fact]
    public async Task GetAsync_Should_Return_Original_Data_Unchanged_After_Order_Feature_Is_Disabled_Then_ReEnabled()
    {
        var ouId = Guid.NewGuid();
        var variantId = Guid.NewGuid();

        _fakeOrderReportAppService.SetBusinessDayLineSales(ouId, new BusinessDayLineSalesDto
        {
            Lines = { new OrderLineSaleFactDto { ProductVariantId = variantId, ProductVariantName = "Kola", Quantity = 3, GrossAmount = 300m, NetExcludingVatAmount = 250m, ServiceType = 1, SalesChannel = 1, Category = "Sold" } }
        });

        var input = new GetSalesReportInput
        {
            OrganizationUnitId = ouId,
            FromBusinessDate = new DateOnly(2026, 8, 23),
            ToBusinessDate = new DateOnly(2026, 8, 23)
        };

        _featureChecker.SetEnabled(OrderFeatures.GroupName, false);
        try
        {
            await WithUnitOfWorkAsync(async () =>
                await Should.ThrowAsync<BusinessException>(() => _salesReportAppService.GetAsync(input)));
        }
        finally
        {
            _featureChecker.SetEnabled(OrderFeatures.GroupName, true);
        }

        await WithUnitOfWorkAsync(async () =>
        {
            _currentOu.Change(ouId);

            var report = await _salesReportAppService.GetAsync(input);

            var variant = report.ByVariant.Single();
            variant.ProductVariantId.ShouldBe(variantId);
            variant.Amounts.SoldQuantity.ShouldBe(3m);
            variant.Amounts.GrossAmount.ShouldBe(300m);
        });
    }

    [Fact]
    public async Task GetAsync_Should_Break_Down_Sold_Lines_By_All_Five_Axes_And_Track_Comp_Waste_Voided_Separately()
    {
        var ouId = Guid.NewGuid();
        var variantId = Guid.NewGuid();
        var categoryId = Guid.NewGuid();

        _fakeProductCategoryAppService.SetVariantCategory(variantId, categoryId, "İçecekler");
        // bkz. REST-218 - departman atanmamış varyant senaryosu, department fake'te BİLEREK set edilmiyor.

        _fakeOrderReportAppService.SetBusinessDayLineSales(ouId, new BusinessDayLineSalesDto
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

        _fakeOrderReportAppService.SetBusinessDayLineSales(ouId, new BusinessDayLineSalesDto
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

        _fakeOrderReportAppService.SetBusinessDayLineSales(ouId, new BusinessDayLineSalesDto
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

        _fakeOrderReportAppService.SetBusinessDayLineSales(ouId, new BusinessDayLineSalesDto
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

    /// <summary>bkz. REST-224 - gün×saat ısı haritası, departman/servis tipi/kanal×saat kırılımı, zirve vurgusu ve dönem karşılaştırması.</summary>
    [Fact]
    public async Task GetHourlyDensityReportAsync_Should_Build_Heatmap_And_Breakdowns_And_Flag_Peak_Cell()
    {
        var ouId = Guid.NewGuid();
        _currentOu.Change(ouId);

        var fromBusinessDate = new DateOnly(2026, 8, 23);
        var toBusinessDate = new DateOnly(2026, 8, 23);
        var (currentFrom, currentTo) = ComputeExpectedRange(fromBusinessDate, toBusinessDate);
        var (previousFrom, previousTo) = ComputeExpectedRange(fromBusinessDate.AddDays(-1), fromBusinessDate.AddDays(-1));

        const int peakDay = 3;
        const int peakHour = 19;
        var variantId = Guid.NewGuid();

        var currentOrders = Enumerable.Range(0, 20)
            .Select(_ => new OrderDensityFactDto { OrderId = Guid.NewGuid(), DayOfWeek = peakDay, Hour = peakHour, ServiceType = 1, SalesChannel = 1, NetRevenueExcludingVat = 50m })
            .ToList();
        currentOrders.Add(new OrderDensityFactDto { OrderId = Guid.NewGuid(), DayOfWeek = 1, Hour = 12, ServiceType = 2, SalesChannel = 2, NetRevenueExcludingVat = 30m });

        var currentLines = new List<LineDensityFactDto>
        {
            new LineDensityFactDto { DayOfWeek = peakDay, Hour = peakHour, ProductVariantId = variantId, NetRevenueExcludingVat = 500m }
        };

        _fakeOrderReportAppService.SetHourlyDensityFacts(ouId, currentFrom, currentTo, new HourlyDensityFactsDto { Orders = currentOrders, Lines = currentLines });
        _fakeOrderReportAppService.SetHourlyDensityFacts(ouId, previousFrom, previousTo, new HourlyDensityFactsDto());
        _fakeDepartmentAppService.SetVariantDepartment(variantId, Guid.NewGuid(), "Mutfak");

        await WithUnitOfWorkAsync(async () =>
        {
            var report = await _salesReportAppService.GetHourlyDensityReportAsync(new GetHourlyDensityReportInput
            {
                OrganizationUnitId = ouId,
                FromBusinessDate = fromBusinessDate,
                ToBusinessDate = toBusinessDate
            });

            report.Heatmap.Count.ShouldBe(7 * 24); // boş kombinasyonlar DAHİL tam matris.

            var peakCell = report.Heatmap.Single(c => c.DayOfWeek == peakDay && c.Hour == peakHour);
            peakCell.OrderCount.ShouldBe(20);
            peakCell.NetRevenueExcludingVat.ShouldBe(1000m);
            peakCell.IsPeak.ShouldBeTrue();

            var typicalCell = report.Heatmap.Single(c => c.DayOfWeek == 1 && c.Hour == 12);
            typicalCell.OrderCount.ShouldBe(1);
            typicalCell.IsPeak.ShouldBeFalse();

            var deptItem = report.ByDepartmentHour.ShouldHaveSingleItem();
            deptItem.DepartmentName.ShouldBe("Mutfak");
            deptItem.Hour.ShouldBe(peakHour);
            deptItem.NetRevenueExcludingVat.ShouldBe(500m);

            report.ByServiceTypeHour.Single(s => s.ServiceType == 1 && s.Hour == peakHour).OrderCount.ShouldBe(20);
            report.BySalesChannelHour.Single(s => s.SalesChannel == 1 && s.Hour == peakHour).OrderCount.ShouldBe(20);

            report.PreviousPeriodComparison.CurrentOrderCount.ShouldBe(21);
            report.PreviousPeriodComparison.PreviousOrderCount.ShouldBe(0);
            report.PreviousPeriodComparison.OrderCountChangePercent.ShouldBeNull(); // önceki dönem 0 - bölme tanımsız, sahte bir yüzde üretilmez.
        });
    }

    [Fact]
    public async Task ExportHourlyDensityReportAsync_Should_Return_Csv_With_Section_Headers()
    {
        var ouId = Guid.NewGuid();
        _currentOu.Change(ouId);

        var fromBusinessDate = new DateOnly(2026, 8, 23);
        var toBusinessDate = new DateOnly(2026, 8, 23);
        var (currentFrom, currentTo) = ComputeExpectedRange(fromBusinessDate, toBusinessDate);
        var (previousFrom, previousTo) = ComputeExpectedRange(fromBusinessDate.AddDays(-1), fromBusinessDate.AddDays(-1));

        _fakeOrderReportAppService.SetHourlyDensityFacts(ouId, currentFrom, currentTo, new HourlyDensityFactsDto
        {
            Orders = { new OrderDensityFactDto { OrderId = Guid.NewGuid(), DayOfWeek = 0, Hour = 10, ServiceType = 1, SalesChannel = 1, NetRevenueExcludingVat = 40m } }
        });
        _fakeOrderReportAppService.SetHourlyDensityFacts(ouId, previousFrom, previousTo, new HourlyDensityFactsDto());

        await WithUnitOfWorkAsync(async () =>
        {
            var csvBytes = await _salesReportAppService.ExportHourlyDensityReportAsync(new GetHourlyDensityReportInput
            {
                OrganizationUnitId = ouId,
                FromBusinessDate = fromBusinessDate,
                ToBusinessDate = toBusinessDate
            });

            var csv = Encoding.UTF8.GetString(csvBytes);
            csv.ShouldContain("== ISI HARITASI (GUN x SAAT) ==");
            csv.ShouldContain("== DEPARTMAN x SAAT ==");
            csv.ShouldContain("== SERVIS TIPI x SAAT ==");
            csv.ShouldContain("== SATIS KANALI x SAAT ==");
            csv.ShouldContain("== DONEM KARSILASTIRMASI ==");
        });
    }
}
