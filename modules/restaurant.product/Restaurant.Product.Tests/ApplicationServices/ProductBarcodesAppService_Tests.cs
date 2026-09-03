using Restaurant.Products.Dtos;
using Restaurant.Products.Entities;
using Restaurant.Products.Enums;
using Restaurant.Products.Services;
using Shouldly;
using System;
using System.Linq;
using System.Threading.Tasks;
using Volo.Abp;
using Volo.Abp.Domain.Repositories;
using Xunit;

namespace Restaurant.Products.Tests.ApplicationServices;

/// <summary>
/// bkz. REST-282 - varyant barkodları ve satış akışının barkod araması.
/// ProductVariantsAppService_Tests ile AYNI entegrasyon test deseni (WithUnitOfWorkAsync).
/// </summary>
public class ProductBarcodesAppService_Tests : ProductIntegrationTestBase
{
    private readonly IProductsAppService _productsAppService;
    private readonly IProductBarcodesAppService _productBarcodesAppService;
    private readonly IRepository<ProductCategory, Guid> _categoryRepository;

    public ProductBarcodesAppService_Tests()
    {
        _productsAppService = GetRequiredService<IProductsAppService>();
        _productBarcodesAppService = GetRequiredService<IProductBarcodesAppService>();
        _categoryRepository = GetRequiredService<IRepository<ProductCategory, Guid>>();
    }

    [Fact]
    public async Task Should_Add_Barcode_To_Variant_And_Derive_Type_From_Value()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var variantId = await CreateVariantAsync("BC-ADD");

            var barcode = await _productBarcodesAppService.CreateAsync(variantId, new CreateOrUpdateProductBarcodeDto
            {
                Value = "5901234123457"
            });

            barcode.ProductVariantId.ShouldBe(variantId);
            barcode.Type.ShouldBe(BarcodeType.Ean13);
            barcode.UnitMultiplier.ShouldBe(1m);
            barcode.IsActive.ShouldBeTrue();

            var list = await _productBarcodesAppService.GetListAsync(variantId);
            list.Count.ShouldBe(1);
        });
    }

    [Fact]
    public async Task Should_Allow_Multiple_Barcodes_On_Same_Variant()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var variantId = await CreateVariantAsync("BC-MULTI");

            await _productBarcodesAppService.CreateAsync(variantId, new CreateOrUpdateProductBarcodeDto { Value = "5901234123457" });
            await _productBarcodesAppService.CreateAsync(variantId, new CreateOrUpdateProductBarcodeDto { Value = "96385074" });

            var list = await _productBarcodesAppService.GetListAsync(variantId);
            list.Count.ShouldBe(2);
        });
    }

    /// <summary>Kabul kriteri: aynı aktif barkod aynı kiracıda iki varyanta atanamaz.</summary>
    [Fact]
    public async Task Should_Reject_Same_Active_Barcode_On_Another_Variant()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var firstVariantId = await CreateVariantAsync("BC-DUP-1");
            var secondVariantId = await CreateVariantAsync("BC-DUP-2");

            await _productBarcodesAppService.CreateAsync(firstVariantId, new CreateOrUpdateProductBarcodeDto { Value = "5901234123457" });

            var exception = await Assert.ThrowsAsync<BusinessException>(async () =>
            {
                await _productBarcodesAppService.CreateAsync(secondVariantId, new CreateOrUpdateProductBarcodeDto { Value = "5901234123457" });
            });

            exception.Code.ShouldBe(ProductErrorCodes.DuplicateBarcode);
        });
    }

    /// <summary>
    /// UPC-A ve EAN-13 yazılışı AYNI barkoddur - okuyucu ayarı yüzünden ikinci varyanta
    /// "farklı" gibi görünen bir değerle atanabilmesi sessiz bir veri hatası olurdu.
    /// </summary>
    [Fact]
    public async Task Should_Reject_Same_Barcode_Written_In_UpcA_And_Ean13_Form()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var firstVariantId = await CreateVariantAsync("BC-NORM-1");
            var secondVariantId = await CreateVariantAsync("BC-NORM-2");

            await _productBarcodesAppService.CreateAsync(firstVariantId, new CreateOrUpdateProductBarcodeDto { Value = "036000291452" });

            var exception = await Assert.ThrowsAsync<BusinessException>(async () =>
            {
                await _productBarcodesAppService.CreateAsync(secondVariantId, new CreateOrUpdateProductBarcodeDto { Value = "0036000291452" });
            });

            exception.Code.ShouldBe(ProductErrorCodes.DuplicateBarcode);
        });
    }

    /// <summary>Pasifleştirilen barkodun değeri serbest kalır - başka bir varyanta atanabilmeli.</summary>
    [Fact]
    public async Task Should_Allow_Reusing_Value_Of_Deactivated_Barcode()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var firstVariantId = await CreateVariantAsync("BC-REUSE-1");
            var secondVariantId = await CreateVariantAsync("BC-REUSE-2");

            var barcode = await _productBarcodesAppService.CreateAsync(firstVariantId, new CreateOrUpdateProductBarcodeDto { Value = "5901234123457" });
            await _productBarcodesAppService.DeactivateAsync(barcode.Id);

            var reassigned = await _productBarcodesAppService.CreateAsync(secondVariantId, new CreateOrUpdateProductBarcodeDto { Value = "5901234123457" });

            reassigned.ProductVariantId.ShouldBe(secondVariantId);
        });
    }

    [Fact]
    public async Task Should_Reject_Invalid_Checksum()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var variantId = await CreateVariantAsync("BC-CHK");

            var exception = await Assert.ThrowsAsync<BusinessException>(async () =>
            {
                await _productBarcodesAppService.CreateAsync(variantId, new CreateOrUpdateProductBarcodeDto
                {
                    Value = "5901234123458",
                    Type = BarcodeType.Ean13
                });
            });

            exception.Code.ShouldBe(ProductErrorCodes.InvalidBarcodeChecksum);
        });
    }

    [Fact]
    public async Task Should_Keep_Only_One_Primary_Barcode_Per_Variant()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var variantId = await CreateVariantAsync("BC-PRIMARY");

            var first = await _productBarcodesAppService.CreateAsync(variantId, new CreateOrUpdateProductBarcodeDto
            {
                Value = "5901234123457",
                IsPrimary = true
            });

            var second = await _productBarcodesAppService.CreateAsync(variantId, new CreateOrUpdateProductBarcodeDto
            {
                Value = "96385074",
                IsPrimary = true
            });

            var list = await _productBarcodesAppService.GetListAsync(variantId);

            list.ShouldContain(b => b.Id == second.Id && b.IsPrimary);
            list.ShouldContain(b => b.Id == first.Id && !b.IsPrimary);
            list.Count(b => b.IsPrimary).ShouldBe(1);
        });
    }

    /* ========================================
     * SATIŞ AKIŞI ARAMASI
     * ======================================== */

    [Fact]
    public async Task Lookup_Should_Resolve_Variant_And_Quantity_From_Barcode()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var variantId = await CreateVariantAsync("BC-LOOKUP");
            await _productBarcodesAppService.CreateAsync(variantId, new CreateOrUpdateProductBarcodeDto
            {
                Value = "5901234123457",
                UnitMultiplier = 24m
            });

            var result = await _productBarcodesAppService.LookupAsync("5901234123457");

            result.ShouldNotBeNull();
            result!.ProductVariantId.ShouldBe(variantId);
            result.Quantity.ShouldBe(24m);
            result.MatchedByBarcode.ShouldBeTrue();
        });
    }

    /// <summary>Okuyucu farklı yazsa bile aynı ürüne düşmeli.</summary>
    [Fact]
    public async Task Lookup_Should_Match_Regardless_Of_UpcA_Or_Ean13_Spelling()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var variantId = await CreateVariantAsync("BC-LOOKUP-NORM");
            await _productBarcodesAppService.CreateAsync(variantId, new CreateOrUpdateProductBarcodeDto { Value = "036000291452" });

            var result = await _productBarcodesAppService.LookupAsync("0036000291452");

            result.ShouldNotBeNull();
            result!.ProductVariantId.ShouldBe(variantId);
        });
    }

    /// <summary>Kabul kriteri: eski varyant kodu araması bozulmamalı.</summary>
    [Fact]
    public async Task Lookup_Should_Fall_Back_To_Variant_Code()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var (variantId, variantCode) = await CreateVariantWithCodeAsync("BC-FALLBACK");

            var result = await _productBarcodesAppService.LookupAsync(variantCode);

            result.ShouldNotBeNull();
            result!.ProductVariantId.ShouldBe(variantId);
            result.Quantity.ShouldBe(1m);
            result.MatchedByBarcode.ShouldBeFalse();
        });
    }

    /// <summary>Pasif barkod satış aramasında DÖNMEZ.</summary>
    [Fact]
    public async Task Lookup_Should_Not_Return_Deactivated_Barcode()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var variantId = await CreateVariantAsync("BC-INACTIVE");
            var barcode = await _productBarcodesAppService.CreateAsync(variantId, new CreateOrUpdateProductBarcodeDto { Value = "5901234123457" });

            await _productBarcodesAppService.DeactivateAsync(barcode.Id);

            var result = await _productBarcodesAppService.LookupAsync("5901234123457");

            result.ShouldBeNull();
        });
    }

    /// <summary>Bulunamayan barkod istisna değil, null sonuçtur - POS kendi mesajını gösterir.</summary>
    [Fact]
    public async Task Lookup_Should_Return_Null_For_Unknown_Value()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var result = await _productBarcodesAppService.LookupAsync("4006381333931");

            result.ShouldBeNull();
        });
    }

    private async Task<Guid> CreateVariantAsync(string codePrefix)
    {
        var (variantId, _) = await CreateVariantWithCodeAsync(codePrefix);
        return variantId;
    }

    /// <summary>Varsayılan varyantın Code'u Product.Code ile aynıdır (bkz. ProductManager.CreateProductAsync) - fallback testi bu kodu kullanır.</summary>
    private async Task<(Guid VariantId, string VariantCode)> CreateVariantWithCodeAsync(string codePrefix)
    {
        var category = await CreateTestCategoryAsync();
        var code = $"{codePrefix}-{Guid.NewGuid():N}".Substring(0, codePrefix.Length + 9);

        var product = await _productsAppService.CreateAsync(new CreateProductDto
        {
            Name = codePrefix,
            Code = code,
            CategoryId = category.Id,
            Price = 10m,
            Unit = "pcs",
            Currency = "TRY"
        });

        var variants = await GetRequiredService<IProductVariantsAppService>().GetListAsync(product.Id);
        return (variants[0].Id, variants[0].Code);
    }

    private async Task<ProductCategory> CreateTestCategoryAsync()
    {
        var code = $"BC-CAT-{Guid.NewGuid():N}".Substring(0, 15);
        var category = new ProductCategory(Guid.NewGuid(), "Barcode Test Category", code);
        return await _categoryRepository.InsertAsync(category, autoSave: true);
    }
}
