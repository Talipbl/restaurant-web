using System;
using System.Threading.Tasks;
using Restaurant.Shared.Entities;
using Restaurant.Shared.Enums;
using Restaurant.Shared.Organizations;
using Shouldly;
using Volo.Abp;
using Xunit;

namespace Restaurant.Shared.Tests.DomainServices;

public class CashSessionManager_Tests : SharedIntegrationTestBase
{
    private readonly CashSessionManager _manager;

    public CashSessionManager_Tests()
    {
        _manager = GetRequiredService<CashSessionManager>();
    }

    [Fact]
    public async Task OpenSessionAsync_Should_Create_An_Open_Session()
    {
        var ouId = Guid.NewGuid();
        var cashierId = Guid.NewGuid();
        var now = DateTime.UtcNow;

        await WithUnitOfWorkAsync(async () =>
        {
            var session = await _manager.OpenSessionAsync(ouId, cashierId, openingFloat: 200m, cashierId, now);

            session.Status.ShouldBe(CashSessionStatus.Open);
            session.OrganizationUnitId.ShouldBe(ouId);
            session.CashierUserId.ShouldBe(cashierId);
            session.OpeningFloat.ShouldBe(200m);
        });
    }

    [Fact]
    public async Task OpenSessionAsync_Should_Throw_When_Same_Cashier_Already_Has_An_Open_Session()
    {
        var ouId = Guid.NewGuid();
        var cashierId = Guid.NewGuid();

        await WithUnitOfWorkAsync(async () =>
        {
            await _manager.OpenSessionAsync(ouId, cashierId, 100m, cashierId, DateTime.UtcNow);
        });

        await WithUnitOfWorkAsync(async () =>
        {
            var exception = await Assert.ThrowsAsync<BusinessException>(async () =>
            {
                await _manager.OpenSessionAsync(ouId, cashierId, 100m, cashierId, DateTime.UtcNow);
            });

            exception.Code.ShouldBe("Shared:CashSession:AlreadyOpen");
        });
    }

    [Fact]
    public async Task OpenSessionAsync_Should_Allow_Different_Cashiers_In_The_Same_Branch_Simultaneously()
    {
        var ouId = Guid.NewGuid();
        var cashier1 = Guid.NewGuid();
        var cashier2 = Guid.NewGuid();

        await WithUnitOfWorkAsync(async () =>
        {
            await _manager.OpenSessionAsync(ouId, cashier1, 100m, cashier1, DateTime.UtcNow);

            var exception = await Record.ExceptionAsync(async () =>
            {
                await _manager.OpenSessionAsync(ouId, cashier2, 150m, cashier2, DateTime.UtcNow);
            });

            exception.ShouldBeNull();
        });
    }

    [Fact]
    public async Task CloseSessionAsync_Should_Compute_Difference_Between_Counted_And_Expected()
    {
        var ouId = Guid.NewGuid();
        var cashierId = Guid.NewGuid();

        CashSession session = null!;
        await WithUnitOfWorkAsync(async () =>
        {
            session = await _manager.OpenSessionAsync(ouId, cashierId, 100m, cashierId, DateTime.UtcNow);
        });

        await WithUnitOfWorkAsync(async () =>
        {
            var closed = await _manager.CloseSessionAsync(session.Id, countedCash: 480m, expectedCash: 500m, cashierId, DateTime.UtcNow);

            closed.Status.ShouldBe(CashSessionStatus.Closed);
            closed.CountedCash.ShouldBe(480m);
            closed.ExpectedCash.ShouldBe(500m);
            closed.Difference.ShouldBe(-20m); // kasa açığı
        });
    }

    [Fact]
    public async Task CloseSessionAsync_Should_Throw_When_Already_Closed()
    {
        var ouId = Guid.NewGuid();
        var cashierId = Guid.NewGuid();

        CashSession session = null!;
        await WithUnitOfWorkAsync(async () =>
        {
            session = await _manager.OpenSessionAsync(ouId, cashierId, 100m, cashierId, DateTime.UtcNow);
        });

        await WithUnitOfWorkAsync(async () =>
        {
            await _manager.CloseSessionAsync(session.Id, 100m, 100m, cashierId, DateTime.UtcNow);
        });

        await WithUnitOfWorkAsync(async () =>
        {
            var exception = await Assert.ThrowsAsync<BusinessException>(async () =>
            {
                await _manager.CloseSessionAsync(session.Id, 100m, 100m, cashierId, DateTime.UtcNow);
            });

            exception.Code.ShouldBe("Shared:CashSession:AlreadyClosed");
        });
    }

    [Fact]
    public async Task AddMovementAsync_Should_Record_Movement_And_Contribute_To_Totals()
    {
        var ouId = Guid.NewGuid();
        var cashierId = Guid.NewGuid();

        CashSession session = null!;
        await WithUnitOfWorkAsync(async () =>
        {
            session = await _manager.OpenSessionAsync(ouId, cashierId, 100m, cashierId, DateTime.UtcNow);
        });

        await WithUnitOfWorkAsync(async () =>
        {
            await _manager.AddMovementAsync(session.Id, CashMovementType.CashTopUp, 50m, "Bozuk para takviyesi");
            await _manager.AddMovementAsync(session.Id, CashMovementType.ExpensePayment, 20m, "Su faturası");
        });

        await WithUnitOfWorkAsync(async () =>
        {
            var (cashIn, cashOut) = await _manager.GetMovementTotalsAsync(session.Id);

            cashIn.ShouldBe(50m);
            cashOut.ShouldBe(20m);
        });
    }

    [Fact]
    public async Task AddMovementAsync_Should_Throw_When_Description_Is_Blank()
    {
        var ouId = Guid.NewGuid();
        var cashierId = Guid.NewGuid();

        CashSession session = null!;
        await WithUnitOfWorkAsync(async () =>
        {
            session = await _manager.OpenSessionAsync(ouId, cashierId, 100m, cashierId, DateTime.UtcNow);
        });

        await WithUnitOfWorkAsync(async () =>
        {
            var exception = await Assert.ThrowsAsync<BusinessException>(async () =>
            {
                await _manager.AddMovementAsync(session.Id, CashMovementType.CashWithdrawal, 10m, "  ");
            });

            exception.Code.ShouldBe("Shared:CashSession:MovementDescriptionRequired");
        });
    }

    [Fact]
    public async Task AddMovementAsync_Should_Throw_When_Session_Is_Closed()
    {
        var ouId = Guid.NewGuid();
        var cashierId = Guid.NewGuid();

        CashSession session = null!;
        await WithUnitOfWorkAsync(async () =>
        {
            session = await _manager.OpenSessionAsync(ouId, cashierId, 100m, cashierId, DateTime.UtcNow);
        });

        await WithUnitOfWorkAsync(async () =>
        {
            await _manager.CloseSessionAsync(session.Id, 100m, 100m, cashierId, DateTime.UtcNow);
        });

        await WithUnitOfWorkAsync(async () =>
        {
            var exception = await Assert.ThrowsAsync<BusinessException>(async () =>
            {
                await _manager.AddMovementAsync(session.Id, CashMovementType.CashWithdrawal, 10m, "Test");
            });

            exception.Code.ShouldBe("Shared:CashSession:AlreadyClosed");
        });
    }

    [Fact]
    public async Task EnsureCashSessionOpenAsync_Should_Throw_When_No_Session_Is_Open()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var exception = await Assert.ThrowsAsync<BusinessException>(async () =>
            {
                await _manager.EnsureCashSessionOpenAsync(Guid.NewGuid());
            });

            exception.Code.ShouldBe("Shared:CashSession:NotOpen");
        });
    }

    [Fact]
    public async Task GetOpenSessionsForBranchAsync_Should_Only_Return_Open_Sessions_For_That_Branch()
    {
        var ouId = Guid.NewGuid();
        var otherOuId = Guid.NewGuid();
        var cashier1 = Guid.NewGuid();
        var cashier2 = Guid.NewGuid();
        var cashier3 = Guid.NewGuid();

        CashSession sessionToClose = null!;
        await WithUnitOfWorkAsync(async () =>
        {
            await _manager.OpenSessionAsync(ouId, cashier1, 100m, cashier1, DateTime.UtcNow);
            sessionToClose = await _manager.OpenSessionAsync(ouId, cashier2, 100m, cashier2, DateTime.UtcNow);
            await _manager.OpenSessionAsync(otherOuId, cashier3, 100m, cashier3, DateTime.UtcNow);
        });

        await WithUnitOfWorkAsync(async () =>
        {
            await _manager.CloseSessionAsync(sessionToClose.Id, 100m, 100m, cashier2, DateTime.UtcNow);
        });

        await WithUnitOfWorkAsync(async () =>
        {
            var openSessions = await _manager.GetOpenSessionsForBranchAsync(ouId);

            openSessions.Count.ShouldBe(1);
            openSessions[0].CashierUserId.ShouldBe(cashier1);
        });
    }
}
