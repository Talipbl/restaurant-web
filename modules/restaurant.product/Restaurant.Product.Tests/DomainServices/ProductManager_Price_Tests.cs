using System;
using System.Threading.Tasks;
using Restaurant.Products.Entities;
using Restaurant.Products.Repositories;
using Restaurant.Products.Services;
using Restaurant.Shared.Data;
using Restaurant.Shared.Enums;
using Restaurant.Shared.Organizations;
using Shouldly;
using Volo.Abp;
using Volo.Abp.Data;
using Volo.Abp.Domain.Repositories;
using Xunit;

namespace Restaurant.Products.Tests.DomainServices;

/// <summary>
/// bkz. REST-180 - ProductManager.GetEffectivePriceAsync/SetVariantPriceForChannelAsync/
/// DeleteVariantPriceAsync: varyant+şube+kanal → varyant+şube (kanal=null) → ProductVariant.Price
/// (varsayılan) fallback zinciri, upsert davranışı ve marj doğrulaması.
///
/// Kurulum (ürün/varyant oluşturma), OrderManager_Tests.cs'teki CreateProductAsync helper'ı İLE
/// AYNI nedenle - ProductManager doğrudan (AppService interface'i ÜZERİNDEN DEĞİL) çağrıldığında
/// UnitOfWork interceptor'ı devreye girmiyor (yalnızca interface-proxy'lenen servisler/repository'ler
/// bundan etkileniyor) - autoSave:true ile doğrudan repository'ye insert edilir.
/// </summary>
public class ProductManager_Price_Tests : ProductIntegrationTestBase
{
    private readonly ProductManager _productManager;
    private readonly IRepository<Product, Guid> _productRepository;
    private readonly IRepository<ProductCategory, Guid> _categoryRepository;
    private readonly IRepository<ProductVariant, Guid> _productVariantRepository;
    private readonly IRepository<ProductOrganizationUnit, Guid> _productOrganizationUnitRepository;
    private readonly IProductVariantPriceRepository _productVariantPriceRepository;
    private readonly IDataFilter _dataFilter;

    public ProductManager_Price_Tests()
    {
        _productManager = GetRequiredService<ProductManager>();
        _productRepository = GetRequiredService<IRepository<Product, Guid>>();
        _categoryRepository = GetRequiredService<IRepository<ProductCategory, Guid>>();
        _productVariantRepository = GetRequiredService<IRepository<ProductVariant, Guid>>();
        _productOrganizationUnitRepository = GetRequiredService<IRepository<ProductOrganizationUnit, Guid>>();
        _productVariantPriceRepository = GetRequiredService<IProductVariantPriceRepository>();
        _dataFilter = GetRequiredService<IDataFilter>();
    }

    private async Task<ProductVariant> CreateVariantAsync(decimal price = 100m)
    {
        var category = new ProductCategory(Guid.NewGuid(), $"Cat-{Guid.NewGuid():N}", $"CAT-{Guid.NewGuid():N}".Substring(0, 15));
        await _categoryRepository.InsertAsync(category, autoSave: true);

        var product = new Product(
            Guid.NewGuid(), $"Product-{Guid.NewGuid():N}", $"SKU-{Guid.NewGuid():N}".Substring(0, 15), category.Id);
        await _productRepository.InsertAsync(product, autoSave: true);

        var variant = new ProductVariant(
            Guid.NewGuid(), product.Id, name: null, code: $"VAR-{Guid.NewGuid():N}".Substring(0, 15),
            price: price, unit: "adet", currency: "TRY", isDefault: true);
        return await _productVariantRepository.InsertAsync(variant, autoSave: true);
    }

    [Fact]
    public async Task GetEffectivePriceAsync_Should_Fall_Back_To_Variant_Default_When_No_Override_Exists()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var ouId = Guid.NewGuid();
            var variant = await CreateVariantAsync(100m);

            var effectivePrice = await _productManager.GetEffectivePriceAsync(variant, ouId, SalesChannel.OnlinePlatform);

            effectivePrice.ShouldBe(100m);
        });
    }

    [Fact]
    public async Task GetEffectivePriceAsync_Should_Prefer_Branch_Price_Over_Variant_Default()
    {
        var ouId = Guid.NewGuid();
        Guid variantId = default;

        await WithUnitOfWorkAsync(async () =>
        {
            var variant = await CreateVariantAsync(100m);
            variantId = variant.Id;

            await _productManager.SetVariantPriceForChannelAsync(
                variant.Id, ouId, salesChannel: null, price: 120m, validateMargin: false);
        });

        await WithUnitOfWorkAsync(async () =>
        {
            var variant = await _productVariantRepository.GetAsync(variantId);
            var effectivePrice = await _productManager.GetEffectivePriceAsync(variant, ouId, SalesChannel.Phone);

            effectivePrice.ShouldBe(120m);
        });
    }

    [Fact]
    public async Task GetEffectivePriceAsync_Should_Prefer_Channel_Specific_Price_Over_Branch_And_Default()
    {
        var ouId = Guid.NewGuid();
        Guid variantId = default;

        await WithUnitOfWorkAsync(async () =>
        {
            var variant = await CreateVariantAsync(100m);
            variantId = variant.Id;

            await _productManager.SetVariantPriceForChannelAsync(
                variant.Id, ouId, salesChannel: null, price: 120m, validateMargin: false);
            await _productManager.SetVariantPriceForChannelAsync(
                variant.Id, ouId, salesChannel: SalesChannel.OnlinePlatform, price: 150m, validateMargin: false);
        });

        await WithUnitOfWorkAsync(async () =>
        {
            var variant = await _productVariantRepository.GetAsync(variantId);
            var onlinePrice = await _productManager.GetEffectivePriceAsync(variant, ouId, SalesChannel.OnlinePlatform);
            var phonePrice = await _productManager.GetEffectivePriceAsync(variant, ouId, SalesChannel.Phone);

            onlinePrice.ShouldBe(150m);
            phonePrice.ShouldBe(120m); // kanala özel fiyatı olmayan kanal, şube varsayılanına düşer
        });
    }

    [Fact]
    public async Task SetVariantPriceForChannelAsync_Should_Update_Existing_Instead_Of_Duplicating()
    {
        var ouId = Guid.NewGuid();
        Guid variantId = default;

        await WithUnitOfWorkAsync(async () =>
        {
            var variant = await CreateVariantAsync(100m);
            variantId = variant.Id;

            await _productManager.SetVariantPriceForChannelAsync(
                variant.Id, ouId, SalesChannel.OnlinePlatform, 140m, validateMargin: false);
        });

        await WithUnitOfWorkAsync(async () =>
        {
            var variant = await _productVariantRepository.GetAsync(variantId);
            await _productManager.SetVariantPriceForChannelAsync(
                variant.Id, ouId, SalesChannel.OnlinePlatform, 160m, validateMargin: false);
        });

        await WithUnitOfWorkAsync(async () =>
        {
            using (_dataFilter.Disable<IMultiOrganizationUnit>())
            {
                var all = await _productVariantPriceRepository.GetListAsync(
                    p => p.ProductVariantId == variantId && p.OrganizationUnitId == ouId);

                all.Count.ShouldBe(1);
                all[0].Price.ShouldBe(160m);
            }
        });
    }

    [Fact]
    public async Task SetVariantPriceForChannelAsync_Should_Validate_Margin_Against_Branch_Cost()
    {
        var ouId = Guid.NewGuid();
        Guid variantId = default;

        await WithUnitOfWorkAsync(async () =>
        {
            var variant = await CreateVariantAsync(100m);
            variantId = variant.Id;

            await _productManager.UpdateProductCostForOrganizationUnitAsync(variant.Id, ouId, 100m, "TRY", Guid.NewGuid(), 1);
        });

        await WithUnitOfWorkAsync(async () =>
        {
            var variant = await _productVariantRepository.GetAsync(variantId);

            // brüt 125, varsayılan %10 KDV ile net 113.64 -> marj ~%13.6, asgari %20'nin ALTINDA
            var exception = await Assert.ThrowsAsync<BusinessException>(async () =>
            {
                await _productManager.SetVariantPriceForChannelAsync(
                    variant.Id, ouId, SalesChannel.OnlinePlatform, 125m);
            });

            exception.Code.ShouldBe(ProductErrorCodes.InsufficientProfitMargin);
        });
    }

    [Fact]
    public async Task DeleteVariantPriceAsync_Should_Fall_Back_To_Lower_Tier()
    {
        var ouId = Guid.NewGuid();
        Guid variantId = default;
        Guid channelPriceId = default;

        await WithUnitOfWorkAsync(async () =>
        {
            var variant = await CreateVariantAsync(100m);
            variantId = variant.Id;

            var channelPrice = await _productManager.SetVariantPriceForChannelAsync(
                variant.Id, ouId, SalesChannel.OnlinePlatform, 150m, validateMargin: false);
            channelPriceId = channelPrice.Id;
        });

        await WithUnitOfWorkAsync(async () =>
        {
            await _productManager.DeleteVariantPriceAsync(channelPriceId);
        });

        await WithUnitOfWorkAsync(async () =>
        {
            var variant = await _productVariantRepository.GetAsync(variantId);
            var effectivePrice = await _productManager.GetEffectivePriceAsync(variant, ouId, SalesChannel.OnlinePlatform);

            effectivePrice.ShouldBe(100m); // varyant+şube+kanal silindi, varyant varsayılanına düştü
        });
    }
}
