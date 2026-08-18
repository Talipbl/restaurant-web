using System;
using Restaurant.Products.Entities;
using Restaurant.Shared.Enums;
using Shouldly;
using Xunit;

namespace Restaurant.Products.Tests.Entities;

/// <summary>bkz. REST-180 - saf domain testleri, DB gerektirmiyor.</summary>
public class ProductVariantPrice_Tests
{
    [Fact]
    public void Ctor_Should_Store_Null_SalesChannel_As_Branch_Wide_Default()
    {
        var price = new ProductVariantPrice(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), null, 100m);

        price.SalesChannel.ShouldBeNull();
        price.Price.ShouldBe(100m);
    }

    [Fact]
    public void Ctor_Should_Store_Specific_SalesChannel()
    {
        var price = new ProductVariantPrice(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), SalesChannel.OnlinePlatform, 100m);

        price.SalesChannel.ShouldBe(SalesChannel.OnlinePlatform);
    }

    [Fact]
    public void SetPrice_Should_Accept_Zero()
    {
        var price = new ProductVariantPrice(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), null, 100m);

        price.SetPrice(0m);

        price.Price.ShouldBe(0m);
    }

    [Fact]
    public void SetPrice_Should_Reject_Negative_Value()
    {
        var price = new ProductVariantPrice(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), null, 100m);

        Should.Throw<ArgumentException>(() => price.SetPrice(-0.01m));
    }
}
