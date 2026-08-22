using System;
using System.Threading.Tasks;
using Restaurant.Shared.Entities;
using Restaurant.Shared.Enums;
using Restaurant.Shared.Organizations;
using Shouldly;
using Volo.Abp;
using Volo.Abp.Domain.Repositories;
using Xunit;

namespace Restaurant.Shared.Tests.DomainServices;

public class BranchOperationStateManager_Tests : SharedIntegrationTestBase
{
    private readonly BranchOperationStateManager _manager;
    private readonly IRepository<BranchOperationState, Guid> _repository;

    public BranchOperationStateManager_Tests()
    {
        _manager = GetRequiredService<BranchOperationStateManager>();
        _repository = GetRequiredService<IRepository<BranchOperationState, Guid>>();
    }

    [Fact]
    public async Task Should_Freeze_Branch_That_Has_No_Existing_State()
    {
        var ouId = Guid.NewGuid();
        var frozenByUserId = Guid.NewGuid();

        await WithUnitOfWorkAsync(async () =>
        {
            await _manager.FreezeAsync(ouId, BranchFreezeReason.StockCount, referenceId: null, frozenByUserId);
        });

        await WithUnitOfWorkAsync(async () =>
        {
            var state = await _repository.GetAsync(ouId);

            state.IsStockFrozen.ShouldBeTrue();
            state.FrozenReason.ShouldBe(BranchFreezeReason.StockCount);
            state.FrozenByUserId.ShouldBe(frozenByUserId);
            state.OrganizationUnitId.ShouldBe(ouId);
        });
    }

    [Fact]
    public async Task Should_Throw_When_Freezing_An_Already_Frozen_Branch_Even_With_Different_Reason()
    {
        var ouId = Guid.NewGuid();
        var frozenByUserId = Guid.NewGuid();

        await WithUnitOfWorkAsync(async () =>
        {
            await _manager.FreezeAsync(ouId, BranchFreezeReason.StockCount, referenceId: null, frozenByUserId);
        });

        await WithUnitOfWorkAsync(async () =>
        {
            var exception = await Assert.ThrowsAsync<BusinessException>(async () =>
            {
                await _manager.FreezeAsync(ouId, BranchFreezeReason.StockCount, referenceId: Guid.NewGuid(), frozenByUserId);
            });

            exception.Code.ShouldBe("Shared:BranchOperation:AlreadyFrozen");
        });
    }

    [Fact]
    public async Task Should_Unfreeze_Branch_And_Clear_Frozen_Fields()
    {
        var ouId = Guid.NewGuid();
        var frozenByUserId = Guid.NewGuid();

        await WithUnitOfWorkAsync(async () =>
        {
            await _manager.FreezeAsync(ouId, BranchFreezeReason.StockCount, referenceId: null, frozenByUserId);
        });

        await WithUnitOfWorkAsync(async () =>
        {
            await _manager.UnfreezeAsync(ouId);
        });

        await WithUnitOfWorkAsync(async () =>
        {
            var state = await _repository.GetAsync(ouId);

            state.IsStockFrozen.ShouldBeFalse();
            state.FrozenReason.ShouldBeNull();
            state.FrozenByUserId.ShouldBeNull();
            state.FrozenAt.ShouldBeNull();
        });
    }

    [Fact]
    public async Task IsStockFrozenAsync_Should_Return_False_For_Branch_Without_Any_State()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var isFrozen = await _manager.IsStockFrozenAsync(Guid.NewGuid());

            isFrozen.ShouldBeFalse();
        });
    }

    [Fact]
    public async Task EnsureStockOperationsAllowedAsync_Should_Throw_For_Frozen_Branch()
    {
        var ouId = Guid.NewGuid();
        var referenceId = Guid.NewGuid();
        var frozenByUserId = Guid.NewGuid();

        await WithUnitOfWorkAsync(async () =>
        {
            await _manager.FreezeAsync(ouId, BranchFreezeReason.StockCount, referenceId, frozenByUserId);
        });

        await WithUnitOfWorkAsync(async () =>
        {
            var exception = await Assert.ThrowsAsync<BusinessException>(async () =>
            {
                await _manager.EnsureStockOperationsAllowedAsync(ouId);
            });

            exception.Code.ShouldBe("Shared:BranchOperation:StockFrozen");

            // bkz. REST-209 - "hangi şube, hangi sayım, kim ne zaman başlattı" kabul kriteri
            exception.Data["FrozenReferenceId"].ShouldBe(referenceId);
            exception.Data["FrozenByUserId"].ShouldBe(frozenByUserId);
            exception.Data["FrozenAt"].ShouldNotBeNull();
        });
    }

    [Fact]
    public async Task EnsureStockOperationsAllowedAsync_Should_Not_Throw_For_Unfrozen_Or_Unknown_Branch()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var exception = await Record.ExceptionAsync(async () =>
            {
                await _manager.EnsureStockOperationsAllowedAsync(Guid.NewGuid());
            });

            exception.ShouldBeNull();
        });
    }

    [Fact]
    public async Task GetFrozenBranchesAsync_Should_Only_Return_Currently_Frozen_Branches()
    {
        var frozenOuId = Guid.NewGuid();
        var unfrozenOuId = Guid.NewGuid();
        var neverFrozenOuId = Guid.NewGuid();
        var frozenByUserId = Guid.NewGuid();

        await WithUnitOfWorkAsync(async () =>
        {
            await _manager.FreezeAsync(frozenOuId, BranchFreezeReason.StockCount, referenceId: null, frozenByUserId);
            await _manager.FreezeAsync(unfrozenOuId, BranchFreezeReason.StockCount, referenceId: null, frozenByUserId);
        });

        await WithUnitOfWorkAsync(async () =>
        {
            await _manager.UnfreezeAsync(unfrozenOuId);
        });

        await WithUnitOfWorkAsync(async () =>
        {
            var frozenBranches = await _manager.GetFrozenBranchesAsync();

            frozenBranches.ShouldContain(s => s.OrganizationUnitId == frozenOuId);
            frozenBranches.ShouldNotContain(s => s.OrganizationUnitId == unfrozenOuId);
            frozenBranches.ShouldNotContain(s => s.OrganizationUnitId == neverFrozenOuId);
        });
    }
}
