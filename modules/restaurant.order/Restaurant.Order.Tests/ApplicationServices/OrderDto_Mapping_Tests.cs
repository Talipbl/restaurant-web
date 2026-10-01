using System;
using Restaurant.Order.Dtos;
using Shouldly;
using Volo.Abp.ObjectMapping;
using Xunit;
using OrderEntity = Restaurant.Order.Entities.Order;

namespace Restaurant.Order.Tests.ApplicationServices;

/// <summary>Mapster çalışma zamanı eşlemesinde sahiplik alanlarının kaybolmadığını doğrular.</summary>
public class OrderDto_Mapping_Tests : OrderIntegrationTestBase
{
    private readonly IObjectMapper<OrderApplicationModule> _objectMapper;

    public OrderDto_Mapping_Tests()
    {
        _objectMapper = GetRequiredService<IObjectMapper<OrderApplicationModule>>();
    }

    [Fact]
    public void OrderDto_Should_Include_Ownership_Fields()
    {
        var branchId = Guid.NewGuid();
        var acquiredAt = DateTime.UtcNow;
        var order = new OrderEntity(Guid.NewGuid(), branchId, "00001-20260904-REST295");
        order.AcquireOwnership(branchId, acquiredAt, expectedVersion: 0);

        var dto = _objectMapper.Map<OrderEntity, OrderDto>(order);

        dto.OwnerOrganizationUnitId.ShouldBe(branchId);
        dto.OwnershipAcquiredAt.ShouldBe(acquiredAt);
        dto.OwnershipVersion.ShouldBe(1);
    }
}
