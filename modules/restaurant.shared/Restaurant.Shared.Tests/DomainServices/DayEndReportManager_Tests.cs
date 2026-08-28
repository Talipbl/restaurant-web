using System;
using System.Threading.Tasks;
using Restaurant.Shared.Entities;
using Restaurant.Shared.Organizations;
using Shouldly;
using Volo.Abp;
using Xunit;

namespace Restaurant.Shared.Tests.DomainServices;

/// <summary>bkz. REST-219 - DayEndReport'un TEK yazma yolu: bir BusinessDay'e en fazla bir rapor, değişiklik yalnızca Regenerate ile.</summary>
public class DayEndReportManager_Tests : SharedIntegrationTestBase
{
    private readonly DayEndReportManager _manager;

    public DayEndReportManager_Tests()
    {
        _manager = GetRequiredService<DayEndReportManager>();
    }

    [Fact]
    public async Task CreateAsync_Should_Create_A_Report_With_Given_Data()
    {
        var ouId = Guid.NewGuid();
        var businessDayId = Guid.NewGuid();
        var businessDate = new DateOnly(2026, 8, 23);
        var userId = Guid.NewGuid();
        var now = new DateTime(2026, 8, 24, 3, 0, 0, DateTimeKind.Utc);

        await WithUnitOfWorkAsync(async () =>
        {
            var report = await _manager.CreateAsync(ouId, businessDayId, businessDate, BuildData(grossRevenue: 1000m), userId, now);

            report.OrganizationUnitId.ShouldBe(ouId);
            report.BusinessDayId.ShouldBe(businessDayId);
            report.BusinessDate.ShouldBe(businessDate);
            report.GrossRevenue.ShouldBe(1000m);
            report.GeneratedByUserId.ShouldBe(userId);
            report.GeneratedAt.ShouldBe(now);
            report.RegenerationCount.ShouldBe(0);
            report.RegeneratedAt.ShouldBeNull();
        });
    }

    [Fact]
    public async Task CreateAsync_Should_Throw_When_A_Report_Already_Exists_For_The_BusinessDay()
    {
        var businessDayId = Guid.NewGuid();

        await WithUnitOfWorkAsync(async () =>
        {
            await _manager.CreateAsync(Guid.NewGuid(), businessDayId, new DateOnly(2026, 8, 23), BuildData(), Guid.NewGuid(), DateTime.UtcNow);
        });

        await WithUnitOfWorkAsync(async () =>
        {
            var exception = await Assert.ThrowsAsync<BusinessException>(async () =>
            {
                await _manager.CreateAsync(Guid.NewGuid(), businessDayId, new DateOnly(2026, 8, 24), BuildData(), Guid.NewGuid(), DateTime.UtcNow);
            });

            exception.Code.ShouldBe("Shared:DayEndReport:AlreadyExists");
        });
    }

    [Fact]
    public async Task GetByBusinessDayIdAsync_Should_Throw_When_No_Report_Exists()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var exception = await Assert.ThrowsAsync<BusinessException>(async () =>
            {
                await _manager.GetByBusinessDayIdAsync(Guid.NewGuid());
            });

            exception.Code.ShouldBe("Shared:DayEndReport:NotFound");
        });
    }

    [Fact]
    public async Task RegenerateAsync_Should_Replace_Data_And_Increment_RegenerationCount()
    {
        var businessDayId = Guid.NewGuid();
        var firstUserId = Guid.NewGuid();
        var secondUserId = Guid.NewGuid();
        var regeneratedAt = new DateTime(2026, 8, 25, 9, 0, 0, DateTimeKind.Utc);

        await WithUnitOfWorkAsync(async () =>
        {
            await _manager.CreateAsync(Guid.NewGuid(), businessDayId, new DateOnly(2026, 8, 23), BuildData(grossRevenue: 1000m), firstUserId, DateTime.UtcNow);
        });

        await WithUnitOfWorkAsync(async () =>
        {
            var regenerated = await _manager.RegenerateAsync(businessDayId, BuildData(grossRevenue: 1500m), secondUserId, regeneratedAt);

            regenerated.GrossRevenue.ShouldBe(1500m);
            regenerated.RegeneratedByUserId.ShouldBe(secondUserId);
            regenerated.RegeneratedAt.ShouldBe(regeneratedAt);
            regenerated.RegenerationCount.ShouldBe(1);
            // İlk üretimin denetim izi kaybolmamalı.
            regenerated.GeneratedByUserId.ShouldBe(firstUserId);
        });

        // bkz. REST-219 kabul kriteri - kaçıncı kez yeniden hesaplandığı her zaman görünür kalır.
        await WithUnitOfWorkAsync(async () =>
        {
            var regeneratedAgain = await _manager.RegenerateAsync(businessDayId, BuildData(grossRevenue: 1600m), secondUserId, regeneratedAt.AddMinutes(5));
            regeneratedAgain.RegenerationCount.ShouldBe(2);
        });
    }

    [Fact]
    public async Task RegenerateAsync_Should_Throw_When_No_Report_Exists()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var exception = await Assert.ThrowsAsync<BusinessException>(async () =>
            {
                await _manager.RegenerateAsync(Guid.NewGuid(), BuildData(), Guid.NewGuid(), DateTime.UtcNow);
            });

            exception.Code.ShouldBe("Shared:DayEndReport:NotFound");
        });
    }

    private static DayEndReportData BuildData(decimal grossRevenue = 0m)
    {
        return new DayEndReportData
        {
            GrossRevenue = grossRevenue,
            PaymentBreakdownJson = "[]",
            ServiceTypeBreakdownJson = "[]",
            SalesChannelBreakdownJson = "[]",
            DepartmentBreakdownJson = "[]"
        };
    }
}
