using System;
using Restaurant.Order.Services;
using Restaurant.Shared.Authority;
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
        var guard = new OrderWriteAuthorityGuard(context);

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
}
