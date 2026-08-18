using Restaurant.Products.Entities;
using Shouldly;
using System;
using Xunit;

namespace Restaurant.Products.Tests.Entities;

/// <summary>bkz. REST-184 - bir kombo/set menü varyantının bileşeni - saf domain testleri.</summary>
public class ProductComponent_Tests
{
    [Fact]
    public void Ctor_Should_Store_Given_Fields()
    {
        var variantId = Guid.NewGuid();
        var componentId = Guid.NewGuid();

        var component = new ProductComponent(Guid.NewGuid(), variantId, componentId, 2m);

        component.ProductVariantId.ShouldBe(variantId);
        component.ComponentProductVariantId.ShouldBe(componentId);
        component.Quantity.ShouldBe(2m);
    }

    [Fact]
    public void Ctor_Should_Reject_Self_Reference()
    {
        var variantId = Guid.NewGuid();

        Should.Throw<ArgumentException>(() => new ProductComponent(Guid.NewGuid(), variantId, variantId, 1m));
    }

    [Fact]
    public void Ctor_Should_Reject_Zero_Or_Negative_Quantity()
    {
        var variantId = Guid.NewGuid();
        var componentId = Guid.NewGuid();

        Should.Throw<ArgumentException>(() => new ProductComponent(Guid.NewGuid(), variantId, componentId, 0m));
        Should.Throw<ArgumentException>(() => new ProductComponent(Guid.NewGuid(), variantId, componentId, -1m));
    }

    [Fact]
    public void SetQuantity_Should_Reject_Zero_Or_Negative()
    {
        var component = new ProductComponent(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), 1m);

        Should.Throw<ArgumentException>(() => component.SetQuantity(0m));
        Should.Throw<ArgumentException>(() => component.SetQuantity(-5m));
    }

    [Fact]
    public void SetQuantity_Should_Update_Value()
    {
        var component = new ProductComponent(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), 1m);

        component.SetQuantity(3.5m);

        component.Quantity.ShouldBe(3.5m);
    }
}
