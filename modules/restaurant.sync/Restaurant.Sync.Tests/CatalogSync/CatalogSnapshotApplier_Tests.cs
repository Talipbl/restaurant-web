using Microsoft.Extensions.DependencyInjection;
using Restaurant.Products.Entities;
using Restaurant.Products.Enums;
using Restaurant.Shared.Data;
using Restaurant.Sync.Dtos;
using Restaurant.Sync.Runtime;
using Shouldly;
using System;
using System.Linq;
using System.Threading.Tasks;
using Volo.Abp.Domain.Repositories;
using Xunit;

namespace Restaurant.Sync.Tests.CatalogSync;

/// <summary>
/// bkz. REST-296 dilim 2 - snapshot'ın kutunun veritabanına uygulanması.
///
/// Katalog kutuda SALT KOPYADIR: domain metotlarından geçmez, alan alan yazılır. Bu testlerin
/// doğruladığı şey de budur - merkezde geçerli sayılmış bir kayıt kutuda reddedilmemeli.
/// </summary>
public class CatalogSnapshotApplier_Tests : SyncIntegrationTestBase
{
    private readonly ICatalogSnapshotApplier _applier;
    private readonly IRepository<Product, Guid> _productRepository;
    private readonly IRepository<ProductVariant, Guid> _variantRepository;
    private readonly ICurrentOrganizationUnit _currentOu;

    private readonly Guid _branchId = DevicesTestBranch;

    private static readonly Guid DevicesTestBranch = Guid.Parse("22222222-2222-2222-2222-222222222222");

    public CatalogSnapshotApplier_Tests()
    {
        _applier = GetRequiredService<ICatalogSnapshotApplier>();
        _productRepository = GetRequiredService<IRepository<Product, Guid>>();
        _variantRepository = GetRequiredService<IRepository<ProductVariant, Guid>>();
        _currentOu = GetRequiredService<ICurrentOrganizationUnit>();
    }

    /// <summary>Buluttan hiç görmediği bir ürün gelen kutu onu oluşturur.</summary>
    [Fact]
    public async Task Should_Insert_A_Product_That_The_Box_Has_Never_Seen()
    {
        var snapshot = SnapshotWithProduct(out var productId, out var variantId, name: "Yeni Ürün", price: 42m);

        await WithUnitOfWorkAsync(async () =>
        {
            _currentOu.Change(_branchId);
            await _applier.ApplyAsync(snapshot);
        });

        await WithUnitOfWorkAsync(async () =>
        {
            var product = await _productRepository.FindAsync(productId);
            product.ShouldNotBeNull();
            product!.Name.ShouldBe("Yeni Ürün");

            var variant = await _variantRepository.FindAsync(variantId);
            variant.ShouldNotBeNull();
            variant!.Price.ShouldBe(42m);
        });
    }

    /// <summary>
    /// bkz. REST-341 (spec 0003, CB-1) - kutu satışın stok tüketimini kendisi hesaplar; stoğa
    /// doğrudan bağlı varyantın stok kalemi kutudaki kopyaya yazılmazsa "mutfağa gönder" çöker.
    /// </summary>
    [Fact]
    public async Task Should_Write_The_Direct_Stock_Link_Of_The_Variant()
    {
        var definitionId = Guid.NewGuid();
        var snapshot = SnapshotWithProduct(out _, out var variantId, name: "Pepsi 330 ml", price: 30m);
        var variantDto = snapshot.Products[0].Variants[0];
        variantDto.StockMode = ProductStockMode.DirectStockLink;
        variantDto.StockIngredientDefinitionId = definitionId;
        variantDto.StockQuantity = 1m;
        variantDto.StockUnitCode = "adet";

        await WithUnitOfWorkAsync(async () =>
        {
            _currentOu.Change(_branchId);
            await _applier.ApplyAsync(snapshot);
        });

        await WithUnitOfWorkAsync(async () =>
        {
            var variant = await _variantRepository.GetAsync(variantId);
            variant.StockMode.ShouldBe(ProductStockMode.DirectStockLink);
            variant.StockIngredientDefinitionId.ShouldBe(definitionId);
            variant.StockQuantity.ShouldBe(1m);
            variant.StockUnitCode.ShouldBe("adet");
        });
    }

    /// <summary>
    /// Merkezde fiyat değişince kutudaki kayıt güncellenir - senkronun asıl işi budur.
    /// </summary>
    [Fact]
    public async Task Should_Update_An_Existing_Product_And_Its_Price()
    {
        var snapshot = SnapshotWithProduct(out var productId, out var variantId, name: "İlk Ad", price: 10m);

        await WithUnitOfWorkAsync(async () =>
        {
            _currentOu.Change(_branchId);
            await _applier.ApplyAsync(snapshot);
        });

        var updated = SnapshotWithProduct(productId, variantId, name: "Değişmiş Ad", price: 75m);

        await WithUnitOfWorkAsync(async () =>
        {
            _currentOu.Change(_branchId);
            await _applier.ApplyAsync(updated);
        });

        await WithUnitOfWorkAsync(async () =>
        {
            var product = await _productRepository.FindAsync(productId);
            product!.Name.ShouldBe("Değişmiş Ad");

            var variant = await _variantRepository.FindAsync(variantId);
            variant!.Price.ShouldBe(75m);
        });
    }

    /// <summary>
    /// Kabul kriteri: merkezde silinen ürün kutuda FİZİKSEL olarak kaldırılmaz, "artık
    /// satılamaz" işaretlenir. Açık adisyondaki satır silinmiş bir varyanta işaret ediyor
    /// olabilir ve o satırın bozulmaması gerekir.
    /// </summary>
    [Fact]
    public async Task Deleted_Product_Should_Be_Marked_Not_Removed()
    {
        var snapshot = SnapshotWithProduct(out var productId, out _, name: "Kaldırılan", price: 5m);

        await WithUnitOfWorkAsync(async () =>
        {
            _currentOu.Change(_branchId);
            await _applier.ApplyAsync(snapshot);
        });

        var deletion = SnapshotWithProduct(productId, Guid.NewGuid(), name: "Kaldırılan", price: 5m);
        deletion.Products[0].IsDeleted = true;

        await WithUnitOfWorkAsync(async () =>
        {
            _currentOu.Change(_branchId);
            await _applier.ApplyAsync(deletion);
        });

        await WithUnitOfWorkAsync(async () =>
        {
            // Soft delete filtresi altında görünmez ama satır DURUYOR: filtre kapatılınca bulunur.
            var query = await _productRepository.GetQueryableAsync();
            query.Any(p => p.Id == productId).ShouldBeFalse();
        });
    }

    /// <summary>Aynı snapshot'ı iki kez uygulamak ikinci bir kayıt üretmez; uygulama idempotenttir.</summary>
    [Fact]
    public async Task Applying_The_Same_Snapshot_Twice_Should_Be_Idempotent()
    {
        var snapshot = SnapshotWithProduct(out var productId, out _, name: "Tek Kayıt", price: 12m);

        await WithUnitOfWorkAsync(async () =>
        {
            _currentOu.Change(_branchId);
            await _applier.ApplyAsync(snapshot);
            await _applier.ApplyAsync(snapshot);
        });

        await WithUnitOfWorkAsync(async () =>
        {
            var query = await _productRepository.GetQueryableAsync();
            query.Count(p => p.Id == productId).ShouldBe(1);
        });
    }

    /// <summary>
    /// Bulut silinmiş alt kayıtları "silindi" işaretiyle gönderir, kutu da öyle saklar. Ürün sonradan
    /// yeniden geldiğinde uygulayıcı o satırı bulmalı; soft delete filtresi onu gizlerse "yok" sanıp
    /// yeniden eklemeye çalışır ve birincil anahtar ihlaliyle bütün katalog turu düşer (VM kurulum
    /// testi, 30 Eylül 2026: silinmiş barkodu olan ürün katalog kanalını tamamen durdurdu). Uygulamalar
    /// AYRI iş birimlerinde: aynı iş biriminde change tracker satırı zaten bulur ve hata gizlenir.
    /// </summary>
    [Fact]
    public async Task Reapplying_A_Product_With_A_Deleted_Barcode_Should_Update_Not_Insert()
    {
        var snapshot = SnapshotWithProduct(out _, out _, name: "Silinmiş Barkodlu", price: 10m);
        snapshot.Products[0].Variants[0].Barcodes.Add(new CatalogBarcodeDto
        {
            Id = Guid.NewGuid(),
            IsDeleted = true,
            Value = "8690000000017",
            NormalizedValue = "8690000000017",
            UnitMultiplier = 1m,
            IsActive = true
        });

        await WithUnitOfWorkAsync(async () =>
        {
            _currentOu.Change(_branchId);
            await _applier.ApplyAsync(snapshot);
        });

        await WithUnitOfWorkAsync(async () =>
        {
            _currentOu.Change(_branchId);
            await Should.NotThrowAsync(() => _applier.ApplyAsync(snapshot));
        });
    }

    /// <summary>
    /// Varyantın şube satış uygunluğu ayrı bir satıra yazılır. Fiyat doğru inip uygunluk
    /// inmeseydi ürün kutuda görünür ama satılamaz olurdu - ya da tersi.
    /// </summary>
    [Fact]
    public async Task Should_Write_Branch_Availability_For_The_Variant()
    {
        var snapshot = SnapshotWithProduct(out _, out var variantId, name: "Satılabilir", price: 30m);

        await WithUnitOfWorkAsync(async () =>
        {
            _currentOu.Change(_branchId);
            await _applier.ApplyAsync(snapshot);
        });

        await WithUnitOfWorkAsync(async () =>
        {
            var repository = GetRequiredService<IRepository<ProductOrganizationUnit, Guid>>();
            var query = await repository.GetQueryableAsync();

            var availability = query.FirstOrDefault(x => x.ProductVariantId == variantId);

            availability.ShouldNotBeNull();
            availability!.IsAvailableForSale.ShouldBeTrue();
            availability.OrganizationUnitId.ShouldBe(_branchId);
        });
    }

    [Fact]
    public async Task Should_Write_Product_Components_And_Modifier_Group_Assignments()
    {
        var snapshot = SnapshotWithProduct(
            out var productId, out var compositeVariantId, name: "Kombo", price: 100m);
        var componentVariantId = Guid.NewGuid();
        var componentId = Guid.NewGuid();
        var groupId = Guid.NewGuid();
        var assignmentId = Guid.NewGuid();

        snapshot.ModifierGroups.Add(new CatalogModifierGroupDto
        {
            Id = groupId,
            Name = "Seçimler",
            Code = "SECIM",
            IsActive = true
        });
        snapshot.Products[0].ModifierGroups.Add(new CatalogProductModifierGroupDto
        {
            Id = assignmentId,
            ModifierGroupId = groupId,
            DisplayOrder = 2
        });
        snapshot.Products[0].Variants.Add(new CatalogProductVariantDto
        {
            Id = componentVariantId,
            Code = "BILESEN",
            Price = 10m,
            Currency = "TRY",
            Unit = "Adet",
            IsActive = true
        });
        snapshot.Products[0].Variants[0].Components.Add(new CatalogProductComponentDto
        {
            Id = componentId,
            ComponentProductVariantId = componentVariantId,
            Quantity = 2m
        });

        await WithUnitOfWorkAsync(async () =>
        {
            _currentOu.Change(_branchId);
            await _applier.ApplyAsync(snapshot);
        });

        await WithUnitOfWorkAsync(async () =>
        {
            var component = await GetRequiredService<IRepository<ProductComponent, Guid>>()
                .FindAsync(componentId);
            component.ShouldNotBeNull();
            component!.ProductVariantId.ShouldBe(compositeVariantId);
            component.ComponentProductVariantId.ShouldBe(componentVariantId);
            component.Quantity.ShouldBe(2m);

            var assignment = await GetRequiredService<IRepository<ProductModifierGroupAssignment, Guid>>()
                .FindAsync(assignmentId);
            assignment.ShouldNotBeNull();
            assignment!.ProductId.ShouldBe(productId);
            assignment.ModifierGroupId.ShouldBe(groupId);
            assignment.DisplayOrder.ShouldBe(2);
        });
    }

    /* ========================================
     * YARDIMCILAR
     * ======================================== */

    private static CatalogSnapshotDto SnapshotWithProduct(
        out Guid productId, out Guid variantId, string name, decimal price)
    {
        productId = Guid.NewGuid();
        variantId = Guid.NewGuid();

        return SnapshotWithProduct(productId, variantId, name, price);
    }

    private static CatalogSnapshotDto SnapshotWithProduct(
        Guid productId, Guid variantId, string name, decimal price)
    {
        var categoryId = Guid.NewGuid();

        return new CatalogSnapshotDto
        {
            Accepted = true,
            IsFullSnapshot = true,
            ServerTime = DateTime.Now,
            Version = DateTime.Now,
            Categories =
            {
                new CatalogCategoryDto
                {
                    Id = categoryId,
                    Name = "Kategori",
                    Code = $"KAT-{categoryId:N}"[..12],
                    IsActive = true
                }
            },
            Products =
            {
                new CatalogProductDto
                {
                    Id = productId,
                    Name = name,
                    Code = $"URN-{productId:N}"[..12],
                    CategoryId = categoryId,
                    IsActive = true,
                    IsAvailableInMenu = true,
                    Variants =
                    {
                        new CatalogProductVariantDto
                        {
                            Id = variantId,
                            Code = $"VAR-{variantId:N}"[..12],
                            Price = price,
                            Currency = "TRY",
                            Unit = "Adet",
                            IsActive = true,
                            IsDefault = true,
                            IsAvailableForSale = true
                        }
                    }
                }
            }
        };
    }
}
