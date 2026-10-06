using System;
using System.Text;
using System.Threading.Tasks;
using Restaurant.Inventory.Entities;
using Restaurant.Inventory.Services;
using Restaurant.Shared.Data;
using Shouldly;
using Volo.Abp.Data;
using Volo.Abp.Domain.Repositories;
using Volo.Abp.MultiTenancy;
using Xunit;

namespace Restaurant.Inventory.Tests.DomainServices;

/// <summary>
/// bkz. REST-345 - şube stok kartının kimliği kutu ve bulutta aynı çıkmalı: kart iki tarafta
/// ayrı ayrı oluşur, kimlik (kiracı, tanım, şube) üçlüsünden türetilir.
/// </summary>
public class IngredientStockCardId_Tests : InventoryIntegrationTestBase
{
    private readonly InventoryManager _inventoryManager;
    private readonly IRepository<Ingredient, Guid> _ingredientRepository;
    private readonly IRepository<IngredientDefinition, Guid> _definitionRepository;
    private readonly ICurrentOrganizationUnit _currentOu;

    public IngredientStockCardId_Tests()
    {
        _inventoryManager = GetRequiredService<InventoryManager>();
        _ingredientRepository = GetRequiredService<IRepository<Ingredient, Guid>>();
        _definitionRepository = GetRequiredService<IRepository<IngredientDefinition, Guid>>();
        _currentOu = GetRequiredService<ICurrentOrganizationUnit>();
    }

    [Fact]
    public void Ad_tabanli_kimlik_RFC_4122_surum_5_ile_uyumlu_olmali()
    {
        // RFC 4122 DNS ad alanı; beklenen değer Python uuid.uuid5(NAMESPACE_DNS, "python.org").
        var dns = Guid.Parse("6ba7b810-9dad-11d1-80b4-00c04fd430c8");

        IngredientStockCardId.CreateVersion5(dns, Encoding.UTF8.GetBytes("python.org"))
            .ShouldBe(Guid.Parse("886313e1-3b8a-5372-9b90-0c9aee199e5d"));
    }

    /// <summary>
    /// Sahadaki kutular aynı kimliği üretmeye devam etmeli: ad alanı ya da girdi sırası değişirse
    /// yeni kartlar kutu ile bulutta yeniden ayrışır ve bütün diğer testler yeşil kalır. Beklenen
    /// değerler uygulamadan değil, Python <c>hashlib.sha1</c> + <c>uuid.UUID(version=5)</c> ile
    /// bağımsız hesaplandı.
    /// </summary>
    [Fact]
    public void Kart_kimligi_sabit_kalmali()
    {
        var definitionId = Guid.Parse("66666666-7777-8888-9999-aaaaaaaaaaaa");
        var branchId = Guid.Parse("bbbbbbbb-cccc-dddd-eeee-ffffffffffff");

        IngredientStockCardId.Create(Guid.Parse("11111111-2222-3333-4444-555555555555"), definitionId, branchId)
            .ShouldBe(Guid.Parse("485754d5-b2a5-5eaa-901b-66853ff9d627"));
        IngredientStockCardId.Create(null, definitionId, branchId)
            .ShouldBe(Guid.Parse("aea1488e-0aed-51a6-a9a3-ed154e1b2922"));
    }

    [Fact]
    public void Kart_kimligi_kiraci_tanim_ve_subeden_belirlenmeli()
    {
        var tenantId = Guid.NewGuid();
        var definitionId = Guid.NewGuid();
        var branchId = Guid.NewGuid();
        var id = IngredientStockCardId.Create(tenantId, definitionId, branchId);

        IngredientStockCardId.Create(tenantId, definitionId, branchId).ShouldBe(id);
        IngredientStockCardId.Create(null, definitionId, branchId).ShouldNotBe(id);
        IngredientStockCardId.Create(tenantId, Guid.NewGuid(), branchId).ShouldNotBe(id);
        IngredientStockCardId.Create(tenantId, definitionId, Guid.NewGuid()).ShouldNotBe(id);
    }

    [Fact]
    public async Task Ilk_hareketle_olusan_kart_turetilmis_kimligi_almali()
    {
        var branchId = Guid.NewGuid();
        _currentOu.Change(branchId);

        await WithUnitOfWorkAsync(async () =>
        {
            var definition = await CreateDefinitionAsync();

            var card = await _inventoryManager.GetOrCreateIngredientAsync(definition.Id, branchId);

            card.Id.ShouldBe(IngredientStockCardId.Create(
                GetRequiredService<ICurrentTenant>().Id, definition.Id, branchId));
        });
    }

    /// <summary>
    /// Pasifleştirilip silinmiş kart: bakiyesi korunur (partiler ve geçmiş bu karta bağlı), ama
    /// aktif döner — üzerinde hareket olan hammadde kullanımdadır.
    /// </summary>
    [Fact]
    public async Task Silinmis_kart_ayni_kimlikle_bakiyesiyle_ve_aktif_olarak_canlanmali()
    {
        var branchId = Guid.NewGuid();
        _currentOu.Change(branchId);
        Guid definitionId = default;
        Guid firstId = default;

        await WithUnitOfWorkAsync(async () =>
        {
            definitionId = (await CreateDefinitionAsync()).Id;
            var card = await _inventoryManager.GetOrCreateIngredientAsync(definitionId, branchId);
            firstId = card.Id;
            card.AdjustStock(3m, "Silinmeden önce kalan stok");
            card.Deactivate();
            await _ingredientRepository.UpdateAsync(card, autoSave: true);
            await _ingredientRepository.DeleteAsync(card, autoSave: true);
        });

        await WithUnitOfWorkAsync(async () =>
        {
            var revived = await _inventoryManager.GetOrCreateIngredientAsync(definitionId, branchId);

            revived.Id.ShouldBe(firstId);
            revived.IsDeleted.ShouldBeFalse();
            revived.IsActive.ShouldBeTrue();
            revived.CurrentStock.ShouldBe(3m);
        });

        await WithUnitOfWorkAsync(async () =>
        {
            using (GetRequiredService<IDataFilter>().Disable<Volo.Abp.ISoftDelete>())
            {
                (await _ingredientRepository.GetListAsync(x =>
                    x.IngredientDefinitionId == definitionId && x.OrganizationUnitId == branchId))
                    .Count.ShouldBe(1);
            }
        });
    }

    private async Task<IngredientDefinition> CreateDefinitionAsync()
    {
        var suffix = Guid.NewGuid().ToString("N")[..8];
        var definition = new IngredientDefinition(Guid.NewGuid(), $"Kart {suffix}", $"CARD-{suffix}",
            new UnitOfMeasure("kg", "Kilogram", UnitType.Weight));
        return await _definitionRepository.InsertAsync(definition, autoSave: true);
    }
}
