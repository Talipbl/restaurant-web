using System;
using Restaurant.Products.Entities;
using Shouldly;
using Xunit;

namespace Restaurant.Products.Tests.Entities;

/// <summary>
/// bkz. REST-181 - Product.TaxRate/ProductCategory.TaxRate ikisi de ürün seviyesinde OPSİYONEL bir
/// override; sınır değer doğrulaması (0-100) - saf domain testleri, DB gerektirmiyor.
/// </summary>
public class ProductTax_Tests
{
    [Fact]
    public void Product_SetTaxRate_Should_Accept_Null_To_Clear_Override()
    {
        var product = new Product(Guid.NewGuid(), "Pizza", "PZ-TAX-001", Guid.NewGuid());
        product.SetTaxRate(10m);

        product.SetTaxRate(null);

        product.TaxRate.ShouldBeNull();
    }

    [Theory]
    [InlineData(0)]
    [InlineData(20)]
    [InlineData(100)]
    public void Product_SetTaxRate_Should_Accept_Values_In_Range(decimal taxRate)
    {
        var product = new Product(Guid.NewGuid(), "Pizza", "PZ-TAX-002", Guid.NewGuid());

        product.SetTaxRate(taxRate);

        product.TaxRate.ShouldBe(taxRate);
    }

    [Fact]
    public void Product_SetTaxRate_Should_Reject_Negative_Value()
    {
        var product = new Product(Guid.NewGuid(), "Pizza", "PZ-TAX-003", Guid.NewGuid());

        Should.Throw<ArgumentException>(() => product.SetTaxRate(-0.01m));
    }

    [Fact]
    public void Product_SetTaxRate_Should_Reject_Value_Above_100()
    {
        var product = new Product(Guid.NewGuid(), "Pizza", "PZ-TAX-004", Guid.NewGuid());

        Should.Throw<ArgumentException>(() => product.SetTaxRate(100.01m));
    }

    [Fact]
    public void ProductCategory_SetTaxRate_Should_Accept_Null_To_Clear_Override()
    {
        var category = new ProductCategory(Guid.NewGuid(), "Pizzalar", "CAT-TAX-001");
        category.SetTaxRate(10m);

        category.SetTaxRate(null);

        category.TaxRate.ShouldBeNull();
    }

    [Fact]
    public void ProductCategory_SetTaxRate_Should_Reject_Negative_Value()
    {
        var category = new ProductCategory(Guid.NewGuid(), "Pizzalar", "CAT-TAX-002");

        Should.Throw<ArgumentException>(() => category.SetTaxRate(-1m));
    }

    [Fact]
    public void ProductCategory_SetTaxRate_Should_Reject_Value_Above_100()
    {
        var category = new ProductCategory(Guid.NewGuid(), "Pizzalar", "CAT-TAX-003");

        Should.Throw<ArgumentException>(() => category.SetTaxRate(101m));
    }
}
