using System;
using System.Threading.Tasks;
using Restaurant.Order.Services;
using Restaurant.Shared.Authority;
using Restaurant.Shared.Organizations;
using Shouldly;
using Volo.Abp;
using Xunit;
using OrderEntity = Restaurant.Order.Entities.Order;

namespace Restaurant.Order.Tests.Entities;

public class Order_Ownership_Tests
{
    [Fact]
    public void New_Order_Should_Be_Cloud_Owned()
    {
        var order = CreateOrder();

        order.OwnerOrganizationUnitId.ShouldBeNull();
        order.OwnershipAcquiredAt.ShouldBeNull();
        order.OwnershipVersion.ShouldBe(0);
    }

    [Fact]
    public void Ownership_Transitions_Should_Increment_Fencing_Version()
    {
        var order = CreateOrder();
        var firstOwner = Guid.NewGuid();
        var secondOwner = Guid.NewGuid();

        order.AcquireOwnership(firstOwner, DateTime.UtcNow, expectedVersion: 0);
        order.TransferOwnership(secondOwner, DateTime.UtcNow, expectedVersion: 1);

        order.OwnerOrganizationUnitId.ShouldBe(secondOwner);
        order.OwnershipVersion.ShouldBe(2);
    }

    [Fact]
    public void Stale_Ownership_Version_Should_Be_Rejected()
    {
        var order = CreateOrder();
        order.AcquireOwnership(Guid.NewGuid(), DateTime.UtcNow, expectedVersion: 0);

        var exception = Assert.Throws<BusinessException>(() =>
            order.TransferOwnership(Guid.NewGuid(), DateTime.UtcNow, expectedVersion: 0));

        exception.Code.ShouldBe(OrderErrorCodes.OrderOwnershipVersionMismatch);
    }

    [Fact]
    public void Guard_Should_Allow_Only_Current_Owner()
    {
        var owner = Guid.NewGuid();
        var otherBranch = Guid.NewGuid();
        var order = CreateOrder();
        order.AcquireOwnership(owner, DateTime.UtcNow, expectedVersion: 0);
        var context = new WriteAuthorityContext();

        // bkz. REST-319 - guard artık şube geçiş kilidini de soruyor. Bu test sahiplik/fencing
        // davranışını izole ölçtüğü için kilitsiz bir şube taklit ediliyor; kilidin kendisi
        // Shared.Tests/BranchCutoverLock_Tests'te sınanır.
        var guard = new OrderWriteAuthorityGuard(context, new UnlockedBranchOperationGuard());

        using (context.Change(WriteAuthority.Branch(owner, expectedOwnershipVersion: 1)))
        {
            guard.EnsureCanWrite(order);
        }

        using (context.Change(WriteAuthority.Branch(otherBranch, expectedOwnershipVersion: 1)))
        {
            var exception = Assert.Throws<BusinessException>(() => guard.EnsureCanWrite(order));
            exception.Code.ShouldBe(OrderErrorCodes.OrderWriteAuthorityMismatch);
        }

        Assert.Throws<BusinessException>(() => guard.EnsureCanWrite(order))
            .Code.ShouldBe(OrderErrorCodes.OrderWriteAuthorityMismatch);
    }

    [Fact]
    public void Authority_Context_Should_Restore_Outer_Scope()
    {
        var branch = Guid.NewGuid();
        var context = new WriteAuthorityContext();

        context.Current.Kind.ShouldBe(WriteAuthorityKind.Cloud);
        using (context.Change(WriteAuthority.Branch(branch)))
        {
            context.Current.OrganizationUnitId.ShouldBe(branch);
        }

        context.Current.Kind.ShouldBe(WriteAuthorityKind.Cloud);
    }

    private static OrderEntity CreateOrder() =>
        new(Guid.NewGuid(), Guid.NewGuid(), "00001-20260904-0001");

    /// <summary>
    /// bkz. REST-319 - hiçbir şubesi kilitli olmayan bir dünya. Sahiplik testleri geçiş
    /// kilidinden bağımsız çalışmalı; kilidin davranışı Shared tarafında sınanır.
    /// </summary>
    private sealed class UnlockedBranchOperationGuard : IBranchOperationGuard
    {
        public Task<bool> IsStockFrozenAsync(Guid organizationUnitId) => Task.FromResult(false);

        public Task EnsureStockOperationsAllowedAsync(Guid organizationUnitId) => Task.CompletedTask;

        public Task EnsureBranchWritesAllowedAsync(Guid organizationUnitId) => Task.CompletedTask;
    }
}
