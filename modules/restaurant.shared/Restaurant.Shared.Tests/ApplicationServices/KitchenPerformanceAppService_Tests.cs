using System;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using Restaurant.Order.Dtos;
using Restaurant.Order.Features;
using Restaurant.Order.Services;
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

/// <summary>bkz. REST-229 - mutfak hazırlık süresi raporu: genel/departman/varyant/saat kırılımı ve eşik aşımı işaretlemesi.</summary>
public class KitchenPerformanceAppService_Tests : SharedIntegrationTestBase
{
    private readonly IKitchenPerformanceAppService _kitchenPerformanceAppService;
    private readonly ICurrentOrganizationUnit _currentOu;
    private readonly FakeOrderReportAppService _fakeOrderReportAppService;
    private readonly FakeDepartmentAppService _fakeDepartmentAppService;
    private readonly FakeFeatureChecker _featureChecker;

    public KitchenPerformanceAppService_Tests()
    {
        _kitchenPerformanceAppService = GetRequiredService<IKitchenPerformanceAppService>();
        _currentOu = GetRequiredService<ICurrentOrganizationUnit>();
        _fakeOrderReportAppService = (FakeOrderReportAppService)GetRequiredService<IOrderReportAppService>();
        _fakeDepartmentAppService = (FakeDepartmentAppService)GetRequiredService<IDepartmentAppService>();
        _featureChecker = (FakeFeatureChecker)GetRequiredService<IFeatureChecker>();
    }

    /// <summary>bkz. SalesReportAppService_Tests.GetAsync_Should_Throw_ReportRequiresDisabledModule_When_Order_Feature_Disabled İLE AYNI gerekçe (bkz. REST-263).</summary>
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
                var exception = await Should.ThrowAsync<BusinessException>(() => _kitchenPerformanceAppService.GetAsync(new GetKitchenPerformanceReportInput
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

    /// <summary>bkz. SalesReportAppService_Tests.ComputeExpectedRange İLE AYNI formül (varsayılan gün başlangıcı 06:00).</summary>
    private static (DateTime From, DateTime To) ComputeExpectedRange(DateOnly fromBusinessDate, DateOnly toBusinessDate, int dayStartHour = 6)
    {
        var from = fromBusinessDate.ToDateTime(TimeOnly.MinValue).AddHours(dayStartHour);
        var to = toBusinessDate.AddDays(1).ToDateTime(TimeOnly.MinValue).AddHours(dayStartHour);
        return (from, to);
    }

    [Fact]
    public async Task GetAsync_Should_Aggregate_Breakdowns_And_Flag_Lines_Over_Threshold()
    {
        var ouId = Guid.NewGuid();
        _currentOu.Change(ouId);

        var fromBusinessDate = new DateOnly(2026, 8, 23);
        var toBusinessDate = new DateOnly(2026, 8, 23);
        var (from, to) = ComputeExpectedRange(fromBusinessDate, toBusinessDate);

        var variantA = Guid.NewGuid();
        var variantB = Guid.NewGuid();
        var departmentId = Guid.NewGuid();

        _fakeDepartmentAppService.SetVariantDepartment(variantA, departmentId, "Mutfak");
        // bkz. REST-218 - departman atanmamış varyant senaryosu, variantB için BİLEREK set edilmiyor.

        _fakeOrderReportAppService.SetKitchenPerformanceFacts(ouId, from, to, new KitchenPerformanceFactsDto
        {
            Lines =
            {
                // Varsayılan eşik (SharedSettings.KitchenPrepTimeThresholdMinutes) 20 dakika - bu satır ALTINDA.
                new LinePrepFactDto { OrderId = Guid.NewGuid(), ProductVariantId = variantA, ProductVariantName = "Izgara Kofte", Hour = 12, PrepMinutes = 10m, ServiceDelayMinutes = 2m, TotalMinutes = 12m },
                // Eşiği AŞAN satır.
                new LinePrepFactDto { OrderId = Guid.NewGuid(), ProductVariantId = variantA, ProductVariantName = "Izgara Kofte", Hour = 12, PrepMinutes = 30m, ServiceDelayMinutes = 5m, TotalMinutes = 35m },
                new LinePrepFactDto { OrderId = Guid.NewGuid(), ProductVariantId = variantB, ProductVariantName = "Limonata", Hour = 13, PrepMinutes = 15m, ServiceDelayMinutes = 3m, TotalMinutes = 18m }
            }
        });

        await WithUnitOfWorkAsync(async () =>
        {
            var report = await _kitchenPerformanceAppService.GetAsync(new GetKitchenPerformanceReportInput
            {
                OrganizationUnitId = ouId,
                FromBusinessDate = fromBusinessDate,
                ToBusinessDate = toBusinessDate
            });

            report.Overall.LineCount.ShouldBe(3);
            report.Overall.AveragePrepMinutes.ShouldBe(18.33m); // (10+30+15)/3

            report.PrepTimeThresholdMinutes.ShouldBe(20);

            var mutfak = report.ByDepartment.Single(d => d.DepartmentId == departmentId);
            mutfak.DepartmentName.ShouldBe("Mutfak");
            mutfak.Metrics.LineCount.ShouldBe(2);
            mutfak.Metrics.AveragePrepMinutes.ShouldBe(20m); // (10+30)/2

            var unassigned = report.ByDepartment.Single(d => d.DepartmentId == null);
            unassigned.Metrics.LineCount.ShouldBe(1);
            unassigned.Metrics.AveragePrepMinutes.ShouldBe(15m);

            var variantAItem = report.ByVariant.Single(v => v.ProductVariantId == variantA);
            variantAItem.Metrics.LineCount.ShouldBe(2);

            report.ByHour.Single(h => h.Hour == 12).Metrics.LineCount.ShouldBe(2);
            report.ByHour.Single(h => h.Hour == 13).Metrics.LineCount.ShouldBe(1);

            var overThresholdLine = report.OverThreshold.ShouldHaveSingleItem();
            overThresholdLine.ProductVariantId.ShouldBe(variantA);
            overThresholdLine.PrepMinutes.ShouldBe(30m);
        });
    }

    [Fact]
    public async Task GetAsync_Should_Return_Empty_Report_When_No_Facts_Exist_For_Range()
    {
        var ouId = Guid.NewGuid();
        _currentOu.Change(ouId);

        var fromBusinessDate = new DateOnly(2026, 8, 23);
        var toBusinessDate = new DateOnly(2026, 8, 23);
        var (from, to) = ComputeExpectedRange(fromBusinessDate, toBusinessDate);

        // bkz. Jira kuralı "damgalar eklenmeden önceki dönem için rapor boş döner" - test double'da
        // BİLEREK hiç fact set edilmiyor (FakeOrderAppService varsayılan olarak boş bir DTO döner).
        _fakeOrderReportAppService.SetKitchenPerformanceFacts(ouId, from, to, new KitchenPerformanceFactsDto());

        await WithUnitOfWorkAsync(async () =>
        {
            var report = await _kitchenPerformanceAppService.GetAsync(new GetKitchenPerformanceReportInput
            {
                OrganizationUnitId = ouId,
                FromBusinessDate = fromBusinessDate,
                ToBusinessDate = toBusinessDate
            });

            report.Overall.LineCount.ShouldBe(0);
            report.ByDepartment.ShouldBeEmpty();
            report.ByVariant.ShouldBeEmpty();
            report.ByHour.ShouldBeEmpty();
            report.OverThreshold.ShouldBeEmpty();
        });
    }

    [Fact]
    public async Task ExportAsync_Should_Return_Csv_With_Section_Headers()
    {
        var ouId = Guid.NewGuid();
        _currentOu.Change(ouId);

        var fromBusinessDate = new DateOnly(2026, 8, 23);
        var toBusinessDate = new DateOnly(2026, 8, 23);
        var (from, to) = ComputeExpectedRange(fromBusinessDate, toBusinessDate);

        _fakeOrderReportAppService.SetKitchenPerformanceFacts(ouId, from, to, new KitchenPerformanceFactsDto
        {
            Lines = { new LinePrepFactDto { OrderId = Guid.NewGuid(), ProductVariantId = Guid.NewGuid(), ProductVariantName = "Kola", Hour = 12, PrepMinutes = 10m, ServiceDelayMinutes = 2m, TotalMinutes = 12m } }
        });

        await WithUnitOfWorkAsync(async () =>
        {
            var csvBytes = await _kitchenPerformanceAppService.ExportAsync(new GetKitchenPerformanceReportInput
            {
                OrganizationUnitId = ouId,
                FromBusinessDate = fromBusinessDate,
                ToBusinessDate = toBusinessDate
            });

            var csv = Encoding.UTF8.GetString(csvBytes);
            csv.ShouldContain("== GENEL ==");
            csv.ShouldContain("== DEPARTMAN ==");
            csv.ShouldContain("== URUN VARYANTI ==");
            csv.ShouldContain("== SAAT DILIMI ==");
            csv.ShouldContain("== ESIK ASIMI");
        });
    }
}
