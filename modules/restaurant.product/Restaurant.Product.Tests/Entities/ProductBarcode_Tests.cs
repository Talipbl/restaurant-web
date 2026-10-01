using Restaurant.Products;
using Restaurant.Products.Entities;
using Restaurant.Products.Enums;
using Shouldly;
using System;
using Volo.Abp;
using Xunit;

namespace Restaurant.Products.Tests.Entities;

/// <summary>bkz. REST-282 - saf domain testleri, DB gerektirmiyor.</summary>
public class ProductBarcode_Tests
{
    /* ========================================
     * NORMALİZASYON
     * ======================================== */

    /// <summary>Aynı fiziksel barkod okuyucu ayarına göre UPC-A (12 hane) veya EAN-13 (başında sıfırla) gelebilir - ikisi de AYNI kanonik değere düşmeli.</summary>
    [Fact]
    public void Normalize_Should_Map_UpcA_And_Ean13_Spelling_To_Same_Value()
    {
        ProductBarcode.Normalize("036000291452")
            .ShouldBe(ProductBarcode.Normalize("0036000291452"));
    }

    [Fact]
    public void Normalize_Should_Pad_Numeric_Values_To_Gtin14()
    {
        ProductBarcode.Normalize("036000291452").Length.ShouldBe(14);
        ProductBarcode.Normalize("96385074").Length.ShouldBe(14);
        ProductBarcode.Normalize("5901234123457").Length.ShouldBe(14);
    }

    [Fact]
    public void Normalize_Should_Strip_Whitespace_And_Hyphens()
    {
        ProductBarcode.Normalize(" 590-1234 123457 ").ShouldBe(ProductBarcode.Normalize("5901234123457"));
    }

    /// <summary>
    /// Türkçe collation tuzağı: SQL UPPER('i') → 'İ' üretir. Normalizasyon uygulamada ve
    /// ToUpperInvariant ile yapıldığından 'i' → 'I' olmalı, 'İ' OLMAMALI.
    /// </summary>
    [Fact]
    public void Normalize_Should_Use_Invariant_Casing_For_Turkish_Dotted_I()
    {
        var normalized = ProductBarcode.Normalize("ic-barkod");

        normalized.ShouldBe("ICBARKOD");
        normalized.ShouldNotContain("İ");
    }

    [Fact]
    public void Normalize_Should_Not_Pad_NonNumeric_Values()
    {
        ProductBarcode.Normalize("ABC123").ShouldBe("ABC123");
    }

    [Fact]
    public void Normalize_Should_Return_Empty_For_Blank_Input()
    {
        ProductBarcode.Normalize(null).ShouldBeEmpty();
        ProductBarcode.Normalize("   ").ShouldBeEmpty();
        ProductBarcode.Normalize(" - ").ShouldBeEmpty();
    }

    /* ========================================
     * TÜR ÇIKARIMI
     * ======================================== */

    [Theory]
    [InlineData("96385074", BarcodeType.Ean8)]
    [InlineData("036000291452", BarcodeType.UpcA)]
    [InlineData("5901234123457", BarcodeType.Ean13)]
    [InlineData("ABC-123", BarcodeType.Internal)]
    [InlineData("12345", BarcodeType.Internal)]
    public void DetectType_Should_Derive_Type_From_Value(string value, BarcodeType expected)
    {
        ProductBarcode.DetectType(value).ShouldBe(expected);
    }

    /* ========================================
     * KONTROL HANESİ
     * ======================================== */

    [Theory]
    [InlineData("96385074")]        // EAN-8
    [InlineData("036000291452")]    // UPC-A
    [InlineData("5901234123457")]   // EAN-13
    public void HasValidGtinChecksum_Should_Accept_Valid_Gtins(string value)
    {
        ProductBarcode.HasValidGtinChecksum(value).ShouldBeTrue();
    }

    [Theory]
    [InlineData("96385075")]
    [InlineData("036000291453")]
    [InlineData("5901234123458")]
    public void HasValidGtinChecksum_Should_Reject_Wrong_Check_Digit(string value)
    {
        ProductBarcode.HasValidGtinChecksum(value).ShouldBeFalse();
    }

    /// <summary>Soldan sıfırla doldurma kontrol hanesi hesabını değiştirmemeli - GTIN-14'e normalize etmenin dayanağı bu.</summary>
    [Fact]
    public void HasValidGtinChecksum_Should_Be_Unaffected_By_Zero_Padding()
    {
        ProductBarcode.HasValidGtinChecksum("036000291452").ShouldBeTrue();
        ProductBarcode.HasValidGtinChecksum("0036000291452").ShouldBeTrue();
        ProductBarcode.HasValidGtinChecksum("00036000291452").ShouldBeTrue();
    }

    /* ========================================
     * OLUŞTURMA VE DOĞRULAMA
     * ======================================== */

    [Fact]
    public void Ctor_Should_Store_Raw_Value_And_Normalized_Value_Separately()
    {
        var barcode = NewBarcode("036000291452", BarcodeType.UpcA);

        barcode.Value.ShouldBe("036000291452");
        barcode.NormalizedValue.ShouldBe(ProductBarcode.Normalize("036000291452"));
        barcode.IsActive.ShouldBeTrue();
        barcode.IsPrimary.ShouldBeFalse();
        barcode.UnitMultiplier.ShouldBe(1m);
    }

    [Fact]
    public void Ctor_Should_Reject_Wrong_Length_For_Fixed_Length_Type()
    {
        var exception = Should.Throw<BusinessException>(() => NewBarcode("1234567", BarcodeType.Ean8));

        exception.Code.ShouldBe(ProductErrorCodes.InvalidBarcodeLength);
    }

    [Fact]
    public void Ctor_Should_Reject_Invalid_Check_Digit()
    {
        var exception = Should.Throw<BusinessException>(() => NewBarcode("5901234123458", BarcodeType.Ean13));

        exception.Code.ShouldBe(ProductErrorCodes.InvalidBarcodeChecksum);
    }

    /// <summary>Internal ve Code128 serbest metindir - kontrol hanesi doğrulanmaz.</summary>
    [Theory]
    [InlineData(BarcodeType.Internal)]
    [InlineData(BarcodeType.Code128)]
    public void Ctor_Should_Not_Validate_Checksum_For_Free_Form_Types(BarcodeType type)
    {
        var barcode = NewBarcode("TERAZI-0001", type);

        barcode.Type.ShouldBe(type);
        barcode.NormalizedValue.ShouldBe("TERAZI0001");
    }

    [Fact]
    public void Ctor_Should_Reject_NonPositive_UnitMultiplier()
    {
        var zero = Should.Throw<BusinessException>(() => NewBarcode("96385074", BarcodeType.Ean8, unitMultiplier: 0m));
        zero.Code.ShouldBe(ProductErrorCodes.BarcodeUnitMultiplierMustBePositive);

        var negative = Should.Throw<BusinessException>(() => NewBarcode("96385074", BarcodeType.Ean8, unitMultiplier: -1m));
        negative.Code.ShouldBe(ProductErrorCodes.BarcodeUnitMultiplierMustBePositive);
    }

    /// <summary>Koli barkodu: bir okutma, koli içi adet kadar satır demek.</summary>
    [Fact]
    public void SetUnitMultiplier_Should_Accept_Case_Quantity()
    {
        var barcode = NewBarcode("5901234123457", BarcodeType.Ean13);

        barcode.SetUnitMultiplier(24m);

        barcode.UnitMultiplier.ShouldBe(24m);
    }

    [Fact]
    public void SetValue_Should_Replace_Both_Raw_And_Normalized_Values()
    {
        var barcode = NewBarcode("5901234123457", BarcodeType.Ean13);

        barcode.SetValue("96385074", BarcodeType.Ean8);

        barcode.Value.ShouldBe("96385074");
        barcode.Type.ShouldBe(BarcodeType.Ean8);
        barcode.NormalizedValue.ShouldBe(ProductBarcode.Normalize("96385074"));
    }

    [Fact]
    public void Deactivate_And_Activate_Should_Toggle_IsActive()
    {
        var barcode = NewBarcode("96385074", BarcodeType.Ean8);

        barcode.Deactivate();
        barcode.IsActive.ShouldBeFalse();

        barcode.Activate();
        barcode.IsActive.ShouldBeTrue();
    }

    private static ProductBarcode NewBarcode(string value, BarcodeType type, decimal unitMultiplier = 1m)
    {
        return new ProductBarcode(Guid.NewGuid(), Guid.NewGuid(), value, type, unitMultiplier);
    }
}
