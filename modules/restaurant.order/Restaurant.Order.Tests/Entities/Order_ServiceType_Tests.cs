using System;
using Restaurant.Order.Entities;
using Shouldly;
using Volo.Abp;
using Xunit;
using OrderEntity = Restaurant.Order.Entities.Order;

namespace Restaurant.Order.Tests.Entities;

/// <summary>
/// Order.SetServiceType kurallarını (REST-127) doğruluyor: DineIn masa ister, diğer servis
/// tiplerinde masa set edilemez. Masa doluluk koordinasyonu (Occupy/Release) burada değil,
/// OrderManager_Tests'te doğrulanıyor.
/// </summary>
public class Order_ServiceType_Tests
{
    [Fact]
    public void Default_ServiceType_Should_Be_Takeaway_Without_Table()
    {
        var order = new OrderEntity(Guid.NewGuid(), Guid.NewGuid(), "00001-20260801-0001");

        order.ServiceType.ShouldBe(ServiceType.Takeaway);
        order.TableId.ShouldBeNull();
    }

    [Fact]
    public void DineIn_Should_Require_TableId()
    {
        var exception = Assert.Throws<BusinessException>(() =>
            new OrderEntity(Guid.NewGuid(), Guid.NewGuid(), "00001-20260801-0001", ServiceType.DineIn, tableId: null));

        exception.Code.ShouldBe(OrderErrorCodes.TableRequiredForDineIn);
    }

    [Fact]
    public void DineIn_Should_Accept_TableId()
    {
        var tableId = Guid.NewGuid();

        var order = new OrderEntity(Guid.NewGuid(), Guid.NewGuid(), "00001-20260801-0001", ServiceType.DineIn, tableId);

        order.ServiceType.ShouldBe(ServiceType.DineIn);
        order.TableId.ShouldBe(tableId);
    }

    [Theory]
    [InlineData(ServiceType.Takeaway)]
    [InlineData(ServiceType.PickUp)]
    public void Non_DineIn_ServiceTypes_Should_Reject_TableId(ServiceType serviceType)
    {
        var exception = Assert.Throws<BusinessException>(() =>
            new OrderEntity(Guid.NewGuid(), Guid.NewGuid(), "00001-20260801-0001", serviceType, tableId: Guid.NewGuid()));

        exception.Code.ShouldBe(OrderErrorCodes.TableNotAllowedForServiceType);
    }

    [Theory]
    [InlineData(ServiceType.Takeaway)]
    [InlineData(ServiceType.PickUp)]
    public void Non_DineIn_ServiceTypes_Should_Succeed_Without_TableId(ServiceType serviceType)
    {
        var order = new OrderEntity(Guid.NewGuid(), Guid.NewGuid(), "00001-20260801-0001", serviceType);

        order.ServiceType.ShouldBe(serviceType);
        order.TableId.ShouldBeNull();
    }
}
