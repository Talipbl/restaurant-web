using Restaurant.Devices;
using Restaurant.Devices.Entities;
using Restaurant.Devices.Enums;
using Restaurant.Devices.Services;
using Restaurant.Products.Entities;
using Restaurant.Products.Enums;
using Restaurant.Sync.Application.Services;
using Restaurant.Sync.Dtos;
using Restaurant.Sync.Services;
using Shouldly;
using System;
using System.Linq;
using System.Threading.Tasks;
using Volo.Abp.Domain.Repositories;
using Volo.Abp.SettingManagement;
using Xunit;

namespace Restaurant.Sync.Tests.CatalogSync;

/// <summary>
/// bkz. REST-296 - katalog senkronunun sunucu ucu. Story'nin kabul kriterlerinden bu dilime
/// düşenler burada doğrulanıyor: kimlik, şube/kiracı daraltması, delta ve silme yayılımı.
/// </summary>
public class CatalogSyncAppService_Tests : SyncIntegrationTestBase
{
    private readonly ICatalogSyncAppService _sync;
    private readonly BranchBoxManager _boxManager;
    private readonly IRepository<Product, Guid> _productRepository;
    private readonly IRepository<ProductVariant, Guid> _variantRepository;
    private readonly IRepository<ProductCategory, Guid> _categoryRepository;
    private readonly IRepository<ProductOrganizationUnit, Guid> _productOuRepository;
    private readonly IRepository<ProductComponent, Guid> _componentRepository;
    private readonly IRepository<ModifierGroup, Guid> _modifierGroupRepository;
    private readonly IRepository<ModifierOption, Guid> _modifierOptionRepository;
    private readonly IRepository<Department, Guid> _departmentRepository;

    public CatalogSyncAppService_Tests()
    {
        _sync = GetRequiredService<ICatalogSyncAppService>();
        _boxManager = GetRequiredService<BranchBoxManager>();
        _productRepository = GetRequiredService<IRepository<Product, Guid>>();
        _variantRepository = GetRequiredService<IRepository<ProductVariant, Guid>>();
        _categoryRepository = GetRequiredService<IRepository<ProductCategory, Guid>>();
        _productOuRepository = GetRequiredService<IRepository<ProductOrganizationUnit, Guid>>();
        _componentRepository = GetRequiredService<IRepository<ProductComponent, Guid>>();
        _modifierGroupRepository = GetRequiredService<IRepository<ModifierGroup, Guid>>();
        _modifierOptionRepository = GetRequiredService<IRepository<ModifierOption, Guid>>();
        _departmentRepository = GetRequiredService<IRepository<Department, Guid>>();
    }

    /* ========================================
     * KİMLİK
     * ======================================== */

    /// <summary>
    /// Tanınmayan kutu istisna ALMAZ: kutu "ulaşamıyorum" ile "tanınmıyorum" durumlarını ayırt
    /// edebilmeli, ikisi farklı prosedür tetikliyor (bkz. ADR.md).
    /// </summary>
    [Fact]
    public async Task Should_Reject_Unknown_Box_Without_Throwing()
    {
        var result = await _sync.GetCatalogAsync(new CatalogSyncRequestDto
        {
            BoxId = Guid.NewGuid(),
            Credential = "yok"
        });

        result.Accepted.ShouldBeFalse();
        result.IsRevoked.ShouldBeFalse();
        result.Products.ShouldBeEmpty();
    }

    [Fact]
    public async Task Should_Reject_Wrong_Credential()
    {
        var (boxId, _) = await ProvisionBoxAsync(Guid.NewGuid());

        var result = await _sync.GetCatalogAsync(new CatalogSyncRequestDto
        {
            BoxId = boxId,
            Credential = "yanlış-sır"
        });

        result.Accepted.ShouldBeFalse();
    }

    /// <summary>
    /// bkz. REST-331 - bootstrap bayrağı AÇIKKEN kutu Enrolled'dır ve orkestratör kataloğu Ready'den
    /// önce çeker. Katalog ucu Active isteseydi kanal tam ihtiyaç anında reddedilir, bulut
    /// CatalogIncomplete deyip aktarımı geri çevirirdi. Bu test kutuyu Enrolled bırakıp doğrular.
    /// </summary>
    [Fact]
    public async Task Should_Serve_The_Catalog_To_An_Enrolled_Box_Before_Activation()
    {
        await WithUnitOfWorkAsync(() => GetRequiredService<ISettingManager>()
            .SetForCurrentTenantAsync(DevicesSettings.RequireBootstrapBeforeActivation, "true"));

        var branchId = Guid.NewGuid();
        var (boxId, credential) = await ProvisionBoxAsync(branchId);
        await CreateProductAsync(branchId, "Ayran");

        await WithUnitOfWorkAsync(async () =>
        {
            var box = await GetRequiredService<IRepository<BranchBox, Guid>>().GetAsync(boxId);
            box.Status.ShouldBe(BranchBoxStatus.Enrolled);
        });

        var result = await _sync.GetCatalogAsync(Request(boxId, credential));

        result.Accepted.ShouldBeTrue();
        result.Products.ShouldContain(p => p.Name == "Ayran");
    }

    /// <summary>İptal edilmiş kutuya bu AÇIKÇA söylenir; kutu açık vardiyayı tamamlayıp durur.</summary>
    [Fact]
    public async Task Should_Tell_A_Revoked_Box_That_It_Is_Revoked()
    {
        var (boxId, credential) = await ProvisionBoxAsync(Guid.NewGuid());

        await WithUnitOfWorkAsync(async () =>
        {
            // bkz. REST-321 - provizyon kutuyu doğrudan Active yaptığı için (bootstrap bayrağı
            // kapalı) normal iptal reddedilir; aktif kutunun yolu acil iptaldir.
            await _boxManager.EmergencyRevokeAsync(boxId, "Kutu değiştirildi");
        });

        var result = await _sync.GetCatalogAsync(new CatalogSyncRequestDto
        {
            BoxId = boxId,
            Credential = credential
        });

        result.Accepted.ShouldBeFalse();
        result.IsRevoked.ShouldBeTrue();
    }

    /* ========================================
     * TAM SNAPSHOT VE DELTA
     * ======================================== */

    /// <summary><c>Since</c> boşsa tam katalog döner - ilk kurulum ve kendini onarma turu.</summary>
    [Fact]
    public async Task Should_Return_Full_Snapshot_When_Since_Is_Null()
    {
        var branchId = Guid.NewGuid();
        var (boxId, credential) = await ProvisionBoxAsync(branchId);
        await CreateProductAsync(branchId, "Ayran");

        var result = await _sync.GetCatalogAsync(Request(boxId, credential));

        result.Accepted.ShouldBeTrue();
        result.IsFullSnapshot.ShouldBeTrue();
        result.Products.ShouldContain(p => p.Name == "Ayran");
        result.Categories.ShouldNotBeEmpty();
    }

    /// <summary>
    /// Kabul kriteri: kesintiden sonra tam katalog yeniden indirilmez. Değişiklik yoksa ve
    /// kutunun sürümü örtüşme penceresinin dışındaysa yanıt boş gelir.
    /// </summary>
    [Fact]
    public async Task Should_Not_Resend_An_Unchanged_Catalog()
    {
        var branchId = Guid.NewGuid();
        var (boxId, credential) = await ProvisionBoxAsync(branchId);
        await CreateProductAsync(branchId, "Değişmeyen Ürün");

        var first = await _sync.GetCatalogAsync(Request(boxId, credential));
        first.Products.ShouldContain(p => p.Name == "Değişmeyen Ürün");

        // Sürümü örtüşme penceresinin ötesine taşıyoruz: pencerenin kendisi ayrı testte.
        var since = first.Version.Add(CatalogSyncAppService.OverlapWindow).AddSeconds(1);

        var second = await _sync.GetCatalogAsync(Request(boxId, credential, since));

        second.IsFullSnapshot.ShouldBeFalse();
        second.Products.ShouldBeEmpty();
        second.Categories.ShouldBeEmpty();
    }

    /// <summary>Kabul kriteri: kutu yalnızca DEĞİŞENLERİ çeker; yeni eklenen kayıt delta'ya girer.</summary>
    [Fact]
    public async Task Should_Return_Newly_Added_Records_In_The_Delta()
    {
        var branchId = Guid.NewGuid();
        var (boxId, credential) = await ProvisionBoxAsync(branchId);
        await CreateProductAsync(branchId, "Eski Ürün");

        var first = await _sync.GetCatalogAsync(Request(boxId, credential));

        await CreateProductAsync(branchId, "Yeni Ürün");

        var second = await _sync.GetCatalogAsync(Request(boxId, credential, first.Version));

        second.IsFullSnapshot.ShouldBeFalse();
        second.Products.ShouldContain(p => p.Name == "Yeni Ürün");
    }

    /// <summary>
    /// Örtüşme penceresi: <c>since</c> olduğu gibi kullanılsaydı, aynı tick'te yazılmış bir kayıt
    /// sınırda düşerdi. Pencere kadar geriye alınan sorgu onu geri getirir - upsert idempotent
    /// olduğu için fazladan gelen kayıt zararsız, eksik gelen kayıt yanlış fiyattır.
    /// </summary>
    [Fact]
    public async Task Should_Re_Send_Records_Inside_The_Overlap_Window()
    {
        var branchId = Guid.NewGuid();
        var (boxId, credential) = await ProvisionBoxAsync(branchId);
        await CreateProductAsync(branchId, "Sınırdaki Ürün");

        var first = await _sync.GetCatalogAsync(Request(boxId, credential));

        // Kutu tam olarak aldığı sürümü geri gönderiyor: kayıt pencere içinde kaldığı için
        // tekrar gelmeli.
        var second = await _sync.GetCatalogAsync(Request(boxId, credential, first.Version));

        second.Products.ShouldContain(p => p.Name == "Sınırdaki Ürün");
    }

    /// <summary>Sürüm, dönen kayıtların en büyük damgasıdır; kutu bunu bir sonraki turda kullanır.</summary>
    [Fact]
    public async Task Version_Should_Not_Exceed_Server_Time()
    {
        var branchId = Guid.NewGuid();
        var (boxId, credential) = await ProvisionBoxAsync(branchId);
        await CreateProductAsync(branchId, "Zaman Ürünü");

        var result = await _sync.GetCatalogAsync(Request(boxId, credential));

        result.Version.ShouldBeLessThanOrEqualTo(result.ServerTime);
        result.Version.ShouldNotBe(default);
    }

    /* ========================================
     * SİLME YAYILIMI
     * ======================================== */

    /// <summary>
    /// Soft delete bir UPDATE'tir ve delta'ya girmek ZORUNDA: girmeseydi merkezde kaldırılan bir
    /// ürün şubede sonsuza dek satılmaya devam ederdi.
    /// </summary>
    [Fact]
    public async Task Deleted_Products_Should_Reach_The_Box_As_Deleted()
    {
        var branchId = Guid.NewGuid();
        var (boxId, credential) = await ProvisionBoxAsync(branchId);
        var productId = await CreateProductAsync(branchId, "Kaldırılacak Ürün");

        var first = await _sync.GetCatalogAsync(Request(boxId, credential));

        await WithUnitOfWorkAsync(async () =>
        {
            await _productRepository.DeleteAsync(productId, autoSave: true);
        });

        var second = await _sync.GetCatalogAsync(Request(boxId, credential, first.Version));

        var deleted = second.Products.FirstOrDefault(p => p.Id == productId);
        deleted.ShouldNotBeNull();
        deleted!.IsDeleted.ShouldBeTrue();
    }

    /* ========================================
     * ŞUBE VE KİRACI DARALTMASI
     * ======================================== */

    /// <summary>
    /// Kabul kriteri: başka şubenin katalog verisi hiçbir koşulda dönmez. Ürün tanımı kiracı
    /// geneli ama ŞUBEYE ÖZEL alanlar (fiyat, satış uygunluğu) yalnızca kutunun kendi şubesinden
    /// gelmeli.
    /// </summary>
    [Fact]
    public async Task Should_Not_Leak_Another_Branch_Availability()
    {
        var myBranch = Guid.NewGuid();
        var otherBranch = Guid.NewGuid();

        var (boxId, credential) = await ProvisionBoxAsync(myBranch);

        // Ürün YALNIZCA diğer şubede satışa açık.
        var productId = await CreateProductAsync(otherBranch, "Başka Şubenin Ürünü");

        var result = await _sync.GetCatalogAsync(Request(boxId, credential));

        var product = result.Products.FirstOrDefault(p => p.Id == productId);
        product.ShouldNotBeNull();

        // Tanım geldi ama bu şubede satışa uygun DEĞİL: şube kaydı yok.
        product!.Variants.ShouldAllBe(v => !v.IsAvailableForSale);
    }

    /// <summary>Kutu, kendi şubesinde satışa açık ürünü uygun olarak görmeli.</summary>
    [Fact]
    public async Task Should_Mark_Own_Branch_Products_As_Available()
    {
        var branchId = Guid.NewGuid();
        var (boxId, credential) = await ProvisionBoxAsync(branchId);
        var productId = await CreateProductAsync(branchId, "Kendi Şubemin Ürünü");

        var result = await _sync.GetCatalogAsync(Request(boxId, credential));

        var product = result.Products.First(p => p.Id == productId);
        product.Variants.ShouldContain(v => v.IsAvailableForSale);
    }

    /// <summary>
    /// Varyant kiracı genelinde, departman şubede. Varyant başka şubenin departmanını gösteriyorsa
    /// kutuya o kimlik GİTMEMELİ: kutu yalnız kendi şubesinin departmanlarını aldığı için varyantı
    /// yazarken yabancı anahtar ihlaliyle düşer ve ilk katalog senkronu hiç tamamlanmaz (VM kurulum
    /// testi, 30 Eylül 2026: Merkez'in departmanını gösteren varyant, yeni şubenin kutusunu kilitledi).
    /// </summary>
    [Fact]
    public async Task Variant_department_of_another_branch_should_reach_the_box_empty()
    {
        var myBranch = Guid.NewGuid();
        var otherBranch = Guid.NewGuid();
        var (boxId, credential) = await ProvisionBoxAsync(myBranch);
        var productId = await CreateProductAsync(myBranch, "Merkezin Mutfağına Bağlı");
        var otherDepartmentId = await CreateDepartmentAsync(otherBranch, "Merkez Mutfak");
        await SetVariantDepartmentAsync(productId, otherDepartmentId);

        var result = await _sync.GetCatalogAsync(Request(boxId, credential));

        result.Products.Single(p => p.Id == productId).Variants.ShouldAllBe(v => v.DepartmentId == null);
        result.Departments.ShouldNotContain(d => d.Id == otherDepartmentId);
    }

    /// <summary>Kutunun kendi şubesindeki departman korunur; boşaltma yalnız yabancı departmana uygulanır.</summary>
    [Fact]
    public async Task Variant_department_of_the_own_branch_should_be_kept()
    {
        var branchId = Guid.NewGuid();
        var (boxId, credential) = await ProvisionBoxAsync(branchId);
        var productId = await CreateProductAsync(branchId, "Kendi Mutfağıma Bağlı");
        var departmentId = await CreateDepartmentAsync(branchId, "Şube Mutfak");
        await SetVariantDepartmentAsync(productId, departmentId);

        var result = await _sync.GetCatalogAsync(Request(boxId, credential));

        result.Products.Single(p => p.Id == productId).Variants.ShouldAllBe(v => v.DepartmentId == departmentId);
        result.Departments.ShouldContain(d => d.Id == departmentId);
    }

    /// <summary>
    /// bkz. REST-341 (spec 0003, CB-1) - kutu satışın stok tüketimini kendisi hesaplar; stoğa
    /// doğrudan bağlı varyantın hangi stok kaleminden ne kadar düşeceği kutuya inmezse "mutfağa
    /// gönder" kutuda sunucu hatası verir. Kutunun aldığı biçim (JSON) üzerinden doğrulanır.
    /// </summary>
    [Fact]
    public async Task Direct_stock_link_of_the_variant_should_reach_the_box()
    {
        var branchId = Guid.NewGuid();
        var definitionId = Guid.NewGuid();
        var (boxId, credential) = await ProvisionBoxAsync(branchId);
        var productId = await CreateProductAsync(branchId, "Pepsi 330 ml");
        await WithUnitOfWorkAsync(async () =>
        {
            foreach (var variant in await _variantRepository.GetListAsync(v => v.ProductId == productId))
            {
                variant.SetStockMode(ProductStockMode.DirectStockLink, definitionId, 1m, "adet");
                await _variantRepository.UpdateAsync(variant, autoSave: true);
            }
        });

        var result = await _sync.GetCatalogAsync(Request(boxId, credential));

        var wire = System.Text.Json.JsonSerializer.SerializeToElement(
            result.Products.Single(p => p.Id == productId).Variants.Single(),
            new System.Text.Json.JsonSerializerOptions(System.Text.Json.JsonSerializerDefaults.Web));
        wire.TryGetProperty("stockIngredientDefinitionId", out var stockDefinition).ShouldBeTrue();
        stockDefinition.GetGuid().ShouldBe(definitionId);
        wire.GetProperty("stockQuantity").GetDecimal().ShouldBe(1m);
        wire.GetProperty("stockUnitCode").GetString().ShouldBe("adet");
    }

    /// <summary>
    /// Ürünü şubede satışa açmak ürün satırına dokunmaz; delta yalnız ürün damgasına baksaydı
    /// değişiklik kutuya hiç gitmezdi (VM kurulum testi, 30 Eylül 2026: açılan ürünler POS'a gelmedi).
    /// Ürün, örtüşme penceresinin dışında kalacak kadar eski olmalı; yoksa test düzeltmesiz de geçer.
    /// </summary>
    [Fact]
    public async Task Enabling_a_product_in_the_branch_should_bring_it_into_the_delta()
    {
        var branchId = Guid.NewGuid();
        var (boxId, credential) = await ProvisionBoxAsync(branchId);
        var productId = await CreateProductAsync(Guid.NewGuid(), "Sonradan Açılan");
        var first = await AdvanceVersionPastOverlapAsync(boxId, credential, branchId);

        await WithUnitOfWorkAsync(async () =>
        {
            var variant = (await _variantRepository.GetListAsync(v => v.ProductId == productId)).Single();
            var availability = new ProductOrganizationUnit(Guid.NewGuid(), variant.Id, branchId);
            availability.Enable();
            await _productOuRepository.InsertAsync(availability, autoSave: true);
        });

        var delta = await _sync.GetCatalogAsync(Request(boxId, credential, first.Version));

        delta.Products.Single(p => p.Id == productId).Variants.ShouldAllBe(v => v.IsAvailableForSale);
    }

    /// <summary>
    /// Varyant fiyatı ürün satırında değil; kutuya gitmezse kutu eski fiyatla satar ve bulut replay'de
    /// yeni fiyatla hesaplayıp satışı kalıcı olarak reddeder.
    /// </summary>
    [Fact]
    public async Task Variant_price_change_should_bring_the_product_into_the_delta()
    {
        var branchId = Guid.NewGuid();
        var (boxId, credential) = await ProvisionBoxAsync(branchId);
        var productId = await CreateProductAsync(branchId, "Fiyatı Değişen");
        var first = await AdvanceVersionPastOverlapAsync(boxId, credential, branchId);

        await WithUnitOfWorkAsync(async () =>
        {
            var variant = (await _variantRepository.GetListAsync(v => v.ProductId == productId)).Single();
            variant.SetPrice(40m);
            await _variantRepository.UpdateAsync(variant, autoSave: true);
        });

        var delta = await _sync.GetCatalogAsync(Request(boxId, credential, first.Version));

        delta.Products.Single(p => p.Id == productId).Variants.Single().Price.ShouldBe(40m);
    }

    [Fact]
    public async Task Component_change_should_return_the_parent_product_in_the_delta()
    {
        var branchId = Guid.NewGuid();
        var (boxId, credential) = await ProvisionBoxAsync(branchId);
        var compositeProductId = await CreateProductAsync(branchId, "Kombo");
        var componentProductId = await CreateProductAsync(branchId, "Bileşen");
        Guid compositeVariantId = default;
        Guid componentVariantId = default;

        var first = await _sync.GetCatalogAsync(Request(boxId, credential));

        await WithUnitOfWorkAsync(async () =>
        {
            var variants = await _variantRepository.GetListAsync();
            compositeVariantId = variants.Single(x => x.ProductId == compositeProductId).Id;
            componentVariantId = variants.Single(x => x.ProductId == componentProductId).Id;
            await _componentRepository.InsertAsync(new ProductComponent(
                Guid.NewGuid(), compositeVariantId, componentVariantId, 2m), autoSave: true);
        });

        var delta = await _sync.GetCatalogAsync(Request(boxId, credential, first.Version));

        var product = delta.Products.Single(x => x.Id == compositeProductId);
        var component = product.Variants.Single(x => x.Id == compositeVariantId).Components.Single();
        component.ComponentProductVariantId.ShouldBe(componentVariantId);
        component.Quantity.ShouldBe(2m);
    }

    [Fact]
    public async Task Modifier_ingredient_deltas_should_travel_with_the_option()
    {
        var branchId = Guid.NewGuid();
        var (boxId, credential) = await ProvisionBoxAsync(branchId);
        var ingredientDefinitionId = Guid.NewGuid();

        await WithUnitOfWorkAsync(async () =>
        {
            var group = new ModifierGroup(
                Guid.NewGuid(), "Ekstralar", "EKSTRA", false, ModifierSelectionType.Multi);
            await _modifierGroupRepository.InsertAsync(group, autoSave: true);
            await _modifierOptionRepository.InsertAsync(new ModifierOption(
                Guid.NewGuid(), group.Id, "Peynir", ingredientDeltas: new[]
                {
                    new ModifierIngredientDelta(ingredientDefinitionId, 0.25m, "kg")
                }), autoSave: true);
        });

        var result = await _sync.GetCatalogAsync(Request(boxId, credential));

        var delta = result.ModifierGroups.Single(x => x.Code == "EKSTRA")
            .Options.Single().IngredientDeltas.Single();
        delta.IngredientDefinitionId.ShouldBe(ingredientDefinitionId);
        delta.DeltaQuantity.ShouldBe(0.25m);
        delta.UnitCode.ShouldBe("kg");
    }

    /* ========================================
     * YARDIMCILAR
     * ======================================== */

    private static CatalogSyncRequestDto Request(Guid boxId, string credential, DateTime? since = null)
    {
        return new CatalogSyncRequestDto
        {
            BoxId = boxId,
            Credential = credential,
            Since = since
        };
    }

    private async Task<(Guid BoxId, string Credential)> ProvisionBoxAsync(Guid organizationUnitId)
    {
        var boxId = Guid.Empty;
        var credential = string.Empty;

        await WithUnitOfWorkAsync(async () =>
        {
            var box = await _boxManager.CreateAsync(organizationUnitId, $"Kutu {organizationUnitId:N}");
            var token = await _boxManager.IssueEnrollmentTokenAsync(box.Id);
            var (enrolled, secret) = await _boxManager.EnrollAsync(box.Id, token);

            boxId = enrolled.Id;
            credential = secret;
        });

        return (boxId, credential);
    }

    /// <summary>
    /// Bir kategori, ürün, varyant ve varyantın şube kaydını kurar. Şube kaydı, ürünün o şubede
    /// satışa açık olmasını sağlar.
    /// </summary>
    private async Task<Guid> CreateProductAsync(Guid organizationUnitId, string name)
    {
        var productId = Guid.NewGuid();

        await WithUnitOfWorkAsync(async () =>
        {
            var suffix = Guid.NewGuid().ToString("N")[..8];

            var category = new ProductCategory(Guid.NewGuid(), $"Kategori {suffix}", $"KAT-{suffix}");
            await _categoryRepository.InsertAsync(category, autoSave: true);

            var product = new Product(productId, name, $"URN-{suffix}", category.Id);
            await _productRepository.InsertAsync(product, autoSave: true);

            var variant = new ProductVariant(
                Guid.NewGuid(), productId, null, $"VAR-{suffix}", 25m, "Adet", "TRY", isDefault: true);
            await _variantRepository.InsertAsync(variant, autoSave: true);

            var availability = new ProductOrganizationUnit(Guid.NewGuid(), variant.Id, organizationUnitId);
            // Şube kaydı varsayılan olarak satışa KAPALI gelir; açmak ayrı bir karardır.
            availability.Enable();
            await _productOuRepository.InsertAsync(availability, autoSave: true);
        });

        return productId;
    }

    /// <summary>
    /// Önceden oluşturulan kayıtları örtüşme penceresinin (5 sn) dışına iter: bekler, sürümü taşıyacak
    /// yeni bir ürün ekler ve kutunun ilk senkronunu yapar. Sonraki delta, eski kayıtları ancak
    /// gerçekten değiştiklerinde döndürür.
    /// </summary>
    private async Task<CatalogSnapshotDto> AdvanceVersionPastOverlapAsync(Guid boxId, string credential, Guid branchId)
    {
        await Task.Delay(CatalogSyncAppService.OverlapWindow + TimeSpan.FromSeconds(1));
        await CreateProductAsync(branchId, "Sürüm Taşıyıcı");

        return await _sync.GetCatalogAsync(Request(boxId, credential));
    }

    private async Task<Guid> CreateDepartmentAsync(Guid organizationUnitId, string name)
    {
        var department = new Department(Guid.NewGuid(), organizationUnitId, name);

        await WithUnitOfWorkAsync(async () =>
            await _departmentRepository.InsertAsync(department, autoSave: true));

        return department.Id;
    }

    private async Task SetVariantDepartmentAsync(Guid productId, Guid departmentId)
    {
        await WithUnitOfWorkAsync(async () =>
        {
            foreach (var variant in await _variantRepository.GetListAsync(v => v.ProductId == productId))
            {
                variant.SetDepartment(departmentId);
                await _variantRepository.UpdateAsync(variant, autoSave: true);
            }
        });
    }
}
