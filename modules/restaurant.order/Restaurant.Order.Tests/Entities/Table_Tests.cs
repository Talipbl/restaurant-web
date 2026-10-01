using System;
using Restaurant.Order.Entities;
using Shouldly;
using Volo.Abp;
using Xunit;

namespace Restaurant.Order.Tests.Entities;

/// <summary>
/// Table saf domain mantığı (REST-126/128) - DB gerektirmiyor.
/// </summary>
public class Table_Tests
{
    private static Table CreateTable(string number = "1")
    {
        return new Table(Guid.NewGuid(), Guid.NewGuid(), number);
    }

    [Fact]
    public void New_Table_Should_Not_Be_Occupied()
    {
        var table = CreateTable();

        table.IsOccupied.ShouldBeFalse();
    }

    [Fact]
    public void Occupy_Should_Mark_Table_As_Occupied()
    {
        var table = CreateTable();

        table.Occupy();

        table.IsOccupied.ShouldBeTrue();
    }

    [Fact]
    public void Occupy_Should_Throw_When_Already_Occupied()
    {
        var table = CreateTable();
        table.Occupy();

        var exception = Assert.Throws<BusinessException>(() => table.Occupy());

        exception.Code.ShouldBe(OrderErrorCodes.TableAlreadyOccupied);
        table.IsOccupied.ShouldBeTrue();
    }

    [Fact]
    public void Release_Should_Mark_Table_As_Free()
    {
        var table = CreateTable();
        table.Occupy();

        table.Release();

        table.IsOccupied.ShouldBeFalse();
    }

    /// <summary>
    /// Release() idempotent olmalı - zaten boş bir masayı serbest bırakmak hata fırlatmamalı
    /// (bkz. OrderManager.CloseOrderAsync - tutarsız durumda bile akış kırılmamalı).
    /// </summary>
    [Fact]
    public void Release_Should_Not_Throw_When_Already_Free()
    {
        var table = CreateTable();

        Should.NotThrow(() => table.Release());

        table.IsOccupied.ShouldBeFalse();
    }

    [Fact]
    public void SetNumber_Should_Throw_When_Null_Or_Whitespace()
    {
        var table = CreateTable();

        Assert.Throws<ArgumentException>(() => table.SetNumber("  "));
    }

    /// <summary>bkz. REST-226 - Zone opsiyonel; boş/whitespace verilirse "atanmamış" anlamına gelen null'a düşürülür, sahte bir değer üretilmez.</summary>
    [Fact]
    public void SetZone_Should_Normalize_Blank_Value_To_Null()
    {
        var table = CreateTable();

        table.SetZone("Teras");
        table.Zone.ShouldBe("Teras");

        table.SetZone("  ");
        table.Zone.ShouldBeNull();
    }
}
