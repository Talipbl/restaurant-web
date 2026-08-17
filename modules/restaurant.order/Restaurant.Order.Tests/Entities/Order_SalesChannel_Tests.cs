using System;
using Restaurant.Shared.Enums;
using Shouldly;
using Xunit;
using OrderEntity = Restaurant.Order.Entities.Order;

namespace Restaurant.Order.Tests.Entities;

/// <summary>
/// bkz. REST-180 - SalesChannel, ServiceType'tan bağımsız ve siparişin KÖKENİ olduğundan
/// oluşturulduktan sonra değiştirilemez (UpdateServiceContext bu alana dokunmuyor) - burada
/// yalnızca ctor'un varsayılan/özel değeri doğru sakladığı doğrulanıyor.
/// </summary>
public class Order_SalesChannel_Tests
{
    [Fact]
    public void Default_SalesChannel_Should_Be_InStore()
    {
        var order = new OrderEntity(Guid.NewGuid(), Guid.NewGuid(), "00001-20260801-0001");

        order.SalesChannel.ShouldBe(SalesChannel.InStore);
    }

    [Theory]
    [InlineData(SalesChannel.InStore)]
    [InlineData(SalesChannel.Phone)]
    [InlineData(SalesChannel.OnlinePlatform)]
    public void Ctor_Should_Store_Explicit_SalesChannel(SalesChannel salesChannel)
    {
        var order = new OrderEntity(
            Guid.NewGuid(), Guid.NewGuid(), "00001-20260801-0001",
            salesChannel: salesChannel);

        order.SalesChannel.ShouldBe(salesChannel);
    }
}
