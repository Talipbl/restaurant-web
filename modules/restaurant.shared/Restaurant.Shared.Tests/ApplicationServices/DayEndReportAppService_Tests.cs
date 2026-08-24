using System;
using System.Security.Claims;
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
using Volo.Abp;
using Volo.Abp.Security.Claims;
using Xunit;

namespace Restaurant.Shared.Tests.ApplicationServices;

/// <summary>
/// bkz. REST-219 - gün sonu (Z) raporu: BusinessDayAppService.CloseAsync tetiklediği üretimden,
/// DayEndReportAppService'in okuma/yeniden hesaplama/dışa aktarım yüzeyine kadar UÇTAN UCA akış.
/// </summary>
public class DayEndReportAppService_Tests : SharedIntegrationTestBase
{
    private readonly IBusinessDayAppService _businessDayAppService;
    private readonly IDayEndReportAppService _dayEndReportAppService;
    private readonly ICurrentOrganizationUnit _currentOu;
    private readonly ICurrentPrincipalAccessor _principalAccessor;
    private readonly FakeOrderReportAppService _fakeOrderReportAppService;
    private readonly FakeDepartmentAppService _fakeDepartmentAppService;

    public DayEndReportAppService_Tests()
    {
        _businessDayAppService = GetRequiredService<IBusinessDayAppService>();
        _dayEndReportAppService = GetRequiredService<IDayEndReportAppService>();
        _currentOu = GetRequiredService<ICurrentOrganizationUnit>();
        _principalAccessor = GetRequiredService<ICurrentPrincipalAccessor>();
        _fakeOrderReportAppService = (FakeOrderReportAppService)GetRequiredService<IOrderReportAppService>();
        _fakeDepartmentAppService = (FakeDepartmentAppService)GetRequiredService<IDepartmentAppService>();
    }

    [Fact]
    public async Task CloseAsync_Should_Generate_A_DayEndReport_Reflecting_The_Sales_Summary()
    {
        var ouId = Guid.NewGuid();
        var userId = Guid.NewGuid();
        var variantId = Guid.NewGuid();
        var departmentId = Guid.NewGuid();

        _fakeOrderReportAppService.SetBusinessDaySalesSummary(ouId, new BusinessDaySalesSummaryDto
        {
            GrossRevenue = 1000m,
            VatAmount = 100m,
            DiscountAmount = 50m,
            NetRevenueAfterDiscount = 950m,
            NetRevenueExcludingVat = 850m,
            OrderCount = 10,
            CashAmount = 400m,
            CardAmount = 550m,
            VariantSales = { new VariantSalesDto { ProductVariantId = variantId, Amount = 300m } }
        });
        _fakeDepartmentAppService.SetVariantDepartment(variantId, departmentId, "Mutfak");

        BusinessDayDto closedDay = null!;

        await WithUnitOfWorkAsync(async () =>
        {
            using (SetCurrentUser(userId))
            {
                _currentOu.Change(ouId);
                await _businessDayAppService.OpenAsync();
                closedDay = await _businessDayAppService.CloseAsync();
            }
        });

        await WithUnitOfWorkAsync(async () =>
        {
            var report = await _dayEndReportAppService.GetAsync(closedDay.Id);

            report.BusinessDayId.ShouldBe(closedDay.Id);
            report.OrganizationUnitId.ShouldBe(ouId);
            report.GeneratedByUserId.ShouldBe(userId);
            report.RegenerationCount.ShouldBe(0);

            report.Sales.GrossRevenue.ShouldBe(1000m);
            report.Sales.NetRevenueExcludingVat.ShouldBe(850m);
            report.Sales.OrderCount.ShouldBe(10);
            report.Sales.AverageOrderAmount.ShouldBe(95m); // 950 / 10
            report.Sales.PaymentBreakdown.ShouldContain(i => i.Key == "Cash" && i.Amount == 400m);
            report.Sales.PaymentBreakdown.ShouldContain(i => i.Key == "Card" && i.Amount == 550m);

            // bkz. REST-219 - misafir/kuver sayısı takip edilmiyor, sahte bir değer üretilmez.
            report.Sales.AveragePerPerson.ShouldBeNull();

            var deptLine = report.Operation.DepartmentBreakdown.ShouldHaveSingleItem();
            deptLine.DepartmentId.ShouldBe(departmentId);
            deptLine.DepartmentName.ShouldBe("Mutfak");
            deptLine.Amount.ShouldBe(300m);
        });
    }

    [Fact]
    public async Task RegenerateAsync_Should_Recompute_And_Increment_RegenerationCount()
    {
        var ouId = Guid.NewGuid();
        var userId = Guid.NewGuid();

        _fakeOrderReportAppService.SetBusinessDaySalesSummary(ouId, new BusinessDaySalesSummaryDto { GrossRevenue = 1000m });

        BusinessDayDto closedDay = null!;

        await WithUnitOfWorkAsync(async () =>
        {
            using (SetCurrentUser(userId))
            {
                _currentOu.Change(ouId);
                await _businessDayAppService.OpenAsync();
                closedDay = await _businessDayAppService.CloseAsync();
            }
        });

        // bkz. REST-219 - kapanıştan SONRA bir düzeltme (ör. maliyet güncellemesi) fark edildi, rapor
        // açıkça yeniden hesaplanıyor.
        _fakeOrderReportAppService.SetBusinessDaySalesSummary(ouId, new BusinessDaySalesSummaryDto { GrossRevenue = 1200m });

        await WithUnitOfWorkAsync(async () =>
        {
            using (SetCurrentUser(userId))
            {
                var regenerated = await _dayEndReportAppService.RegenerateAsync(closedDay.Id);

                regenerated.Sales.GrossRevenue.ShouldBe(1200m);
                regenerated.RegenerationCount.ShouldBe(1);
                regenerated.RegeneratedByUserId.ShouldBe(userId);
            }
        });
    }

    /// <summary>bkz. REST-219 kabul kriteri - yalnızca KAPANMIŞ bir güne ait rapor yeniden hesaplanabilir.</summary>
    [Fact]
    public async Task RegenerateAsync_Should_Throw_When_BusinessDay_Is_Still_Open()
    {
        var ouId = Guid.NewGuid();
        var userId = Guid.NewGuid();

        BusinessDayDto openDay = null!;

        await WithUnitOfWorkAsync(async () =>
        {
            using (SetCurrentUser(userId))
            {
                _currentOu.Change(ouId);
                openDay = await _businessDayAppService.OpenAsync();
            }
        });

        await WithUnitOfWorkAsync(async () =>
        {
            var exception = await Assert.ThrowsAsync<BusinessException>(async () =>
            {
                await _dayEndReportAppService.RegenerateAsync(openDay.Id);
            });

            exception.Code.ShouldBe("Shared:DayEndReport:BusinessDayNotClosed");
        });
    }

    [Fact]
    public async Task ExportAsync_Should_Return_A_NonEmpty_Turkish_Text_Report()
    {
        var ouId = Guid.NewGuid();
        var userId = Guid.NewGuid();

        _fakeOrderReportAppService.SetBusinessDaySalesSummary(ouId, new BusinessDaySalesSummaryDto { GrossRevenue = 750m, OrderCount = 5 });

        BusinessDayDto closedDay = null!;

        await WithUnitOfWorkAsync(async () =>
        {
            using (SetCurrentUser(userId))
            {
                _currentOu.Change(ouId);
                await _businessDayAppService.OpenAsync();
                closedDay = await _businessDayAppService.CloseAsync();
            }
        });

        await WithUnitOfWorkAsync(async () =>
        {
            var bytes = await _dayEndReportAppService.ExportAsync(closedDay.Id);
            var text = Encoding.UTF8.GetString(bytes);

            text.ShouldContain("GÜN SONU (Z) RAPORU");
            text.ShouldContain("750");
        });
    }

    /// <summary>bkz. Order.Tests.OrderAppService_Tests.SetCurrentUser İLE AYNI desen.</summary>
    private IDisposable SetCurrentUser(Guid userId)
    {
        var identity = new ClaimsIdentity();
        identity.AddClaim(new Claim(AbpClaimTypes.UserId, userId.ToString()));
        return _principalAccessor.Change(new ClaimsPrincipal(identity));
    }
}
