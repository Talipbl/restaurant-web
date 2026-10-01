using System;
using System.Threading.Tasks;
using System.Text.Json;
using Restaurant.Shared.Entities;
using Restaurant.Shared.Enums;
using Restaurant.Shared.Organizations;
using Restaurant.Shared.Sync;
using Shouldly;
using Volo.Abp;
using Volo.Abp.Domain.Repositories;
using Xunit;

namespace Restaurant.Shared.Tests.DomainServices;

public class BusinessDayManager_Tests : SharedIntegrationTestBase
{
    private readonly BusinessDayManager _manager;
    private readonly IRepository<BusinessDay, Guid> _businessDayRepository;

    public BusinessDayManager_Tests()
    {
        _manager = GetRequiredService<BusinessDayManager>();
        _businessDayRepository = GetRequiredService<IRepository<BusinessDay, Guid>>();
    }

    [Fact]
    public async Task OpenDayAsync_Should_Create_An_Open_BusinessDay_Using_Default_StartHour()
    {
        var ouId = Guid.NewGuid();
        var openedByUserId = Guid.NewGuid();
        var now = new DateTime(2026, 8, 23, 10, 0, 0, DateTimeKind.Utc); // 06:00 varsayılan başlangıçtan sonra

        await WithUnitOfWorkAsync(async () =>
        {
            var day = await _manager.OpenDayAsync(ouId, openedByUserId, now);

            day.Status.ShouldBe(BusinessDayStatus.Open);
            day.OrganizationUnitId.ShouldBe(ouId);
            day.OpenedByUserId.ShouldBe(openedByUserId);
            day.BusinessDate.ShouldBe(DateOnly.FromDateTime(now));
        });
    }

    [Fact]
    public async Task OpenDayAsync_Before_DayStartHour_Should_Use_Previous_Calendar_Date()
    {
        var ouId = Guid.NewGuid();
        var openedByUserId = Guid.NewGuid();
        // bkz. REST-215 Problem - varsayılan gün başlangıcı 06:00; 01:30'daki bir açılış bir
        // önceki takvim gününün iş günü olmalı.
        var now = new DateTime(2026, 8, 23, 1, 30, 0, DateTimeKind.Utc);

        await WithUnitOfWorkAsync(async () =>
        {
            var day = await _manager.OpenDayAsync(ouId, openedByUserId, now);

            day.BusinessDate.ShouldBe(new DateOnly(2026, 8, 22));
        });
    }

    [Fact]
    public async Task Replay_Should_Preserve_Offline_BusinessDate()
    {
        var ouId = Guid.NewGuid();
        var operation = new ReplayOperation(
            Guid.NewGuid(),
            Guid.NewGuid(),
            new DateTime(2026, 8, 23, 1, 30, 0, DateTimeKind.Utc),
            JsonSerializer.Deserialize<JsonElement>("{\"businessDate\":\"2026-08-22\"}"));

        using (new ReplayContext().Change(operation))
        {
            await WithUnitOfWorkAsync(async () =>
            {
                var day = await _manager.OpenDayAsync(
                    ouId,
                    Guid.NewGuid(),
                    new DateTime(2026, 9, 6, 12, 0, 0, DateTimeKind.Utc));

                day.BusinessDate.ShouldBe(new DateOnly(2026, 8, 22));
                day.Id.ShouldBe(operation.AggregateId);
            });
        }
    }

    [Fact]
    public async Task OpenDayAsync_Should_Throw_When_A_Day_Is_Already_Open()
    {
        var ouId = Guid.NewGuid();
        var openedByUserId = Guid.NewGuid();
        var now = new DateTime(2026, 8, 23, 10, 0, 0, DateTimeKind.Utc);

        await WithUnitOfWorkAsync(async () =>
        {
            await _manager.OpenDayAsync(ouId, openedByUserId, now);
        });

        await WithUnitOfWorkAsync(async () =>
        {
            var exception = await Assert.ThrowsAsync<BusinessException>(async () =>
            {
                await _manager.OpenDayAsync(ouId, openedByUserId, now.AddDays(1));
            });

            exception.Code.ShouldBe("Shared:BusinessDay:PreviousDayNotClosed");
        });
    }

    [Fact]
    public async Task CloseDayAsync_Should_Close_The_Open_Day_And_Allow_Reopening_Afterwards()
    {
        var ouId = Guid.NewGuid();
        var userId = Guid.NewGuid();
        var openedAt = new DateTime(2026, 8, 23, 10, 0, 0, DateTimeKind.Utc);
        var closedAt = new DateTime(2026, 8, 24, 3, 0, 0, DateTimeKind.Utc);

        await WithUnitOfWorkAsync(async () =>
        {
            await _manager.OpenDayAsync(ouId, userId, openedAt);
        });

        await WithUnitOfWorkAsync(async () =>
        {
            var closed = await _manager.CloseDayAsync(ouId, userId, closedAt);

            closed.Status.ShouldBe(BusinessDayStatus.Closed);
            closed.ClosedAt.ShouldBe(closedAt);
            closed.ClosedByUserId.ShouldBe(userId);
        });

        await WithUnitOfWorkAsync(async () =>
        {
            var isOpen = await _manager.IsDayOpenAsync(ouId);
            isOpen.ShouldBeFalse();
        });

        // bkz. REST-215 kabul kriteri - önceki gün kapatıldıktan sonra yenisi açılabilmeli.
        await WithUnitOfWorkAsync(async () =>
        {
            var reopened = await _manager.OpenDayAsync(ouId, userId, closedAt.AddHours(4));
            reopened.Status.ShouldBe(BusinessDayStatus.Open);
        });
    }

    [Fact]
    public async Task CloseDayAsync_Should_Throw_When_No_Day_Is_Open()
    {
        var ouId = Guid.NewGuid();

        await WithUnitOfWorkAsync(async () =>
        {
            var exception = await Assert.ThrowsAsync<BusinessException>(async () =>
            {
                await _manager.CloseDayAsync(ouId, Guid.NewGuid(), DateTime.UtcNow);
            });

            exception.Code.ShouldBe("Shared:BusinessDay:NotOpen");
        });
    }

    [Fact]
    public async Task EnsureDayOpenAsync_Should_Throw_When_No_Day_Is_Open()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var exception = await Assert.ThrowsAsync<BusinessException>(async () =>
            {
                await _manager.EnsureDayOpenAsync(Guid.NewGuid());
            });

            exception.Code.ShouldBe("Shared:BusinessDay:NotOpen");
        });
    }

    [Fact]
    public async Task EnsureDayOpenAsync_Should_Not_Throw_When_Day_Is_Open()
    {
        var ouId = Guid.NewGuid();

        await WithUnitOfWorkAsync(async () =>
        {
            await _manager.OpenDayAsync(ouId, Guid.NewGuid(), DateTime.UtcNow);
        });

        await WithUnitOfWorkAsync(async () =>
        {
            var exception = await Record.ExceptionAsync(async () =>
            {
                await _manager.EnsureDayOpenAsync(ouId);
            });

            exception.ShouldBeNull();
        });
    }

    [Fact]
    public async Task UpdateDayStartHourAsync_Should_Change_The_Computed_BusinessDate()
    {
        var ouId = Guid.NewGuid();

        await WithUnitOfWorkAsync(async () =>
        {
            await _manager.UpdateDayStartHourAsync(ouId, 4);
        });

        await WithUnitOfWorkAsync(async () =>
        {
            var dayStartHour = await _manager.GetDayStartHourAsync(ouId);
            dayStartHour.ShouldBe(4);
        });

        // 05:00, yeni 04:00 eşiğinin ÜZERİNDE - artık aynı takvim gününe düşmeli (varsayılan 06:00
        // altında kalsaydı bir önceki güne düşerdi).
        var now = new DateTime(2026, 8, 23, 5, 0, 0, DateTimeKind.Utc);

        await WithUnitOfWorkAsync(async () =>
        {
            var businessDate = await _manager.ComputeBusinessDateAsync(ouId, now);
            businessDate.ShouldBe(DateOnly.FromDateTime(now));
        });
    }

    [Fact]
    public async Task UpdateDayStartHourAsync_Should_Throw_For_Out_Of_Range_Hour()
    {
        var ouId = Guid.NewGuid();

        await WithUnitOfWorkAsync(async () =>
        {
            var exception = await Assert.ThrowsAsync<BusinessException>(async () =>
            {
                await _manager.UpdateDayStartHourAsync(ouId, 24);
            });

            exception.Code.ShouldBe("Shared:BusinessDay:InvalidStartHour");
        });
    }
}
