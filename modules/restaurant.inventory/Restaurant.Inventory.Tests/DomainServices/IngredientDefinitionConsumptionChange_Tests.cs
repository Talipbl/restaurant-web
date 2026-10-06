using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Restaurant.Inventory.Dtos.IngredientDtos;
using Restaurant.Inventory.Entities;
using Restaurant.Inventory.Services;
using Restaurant.Shared.Data;
using Shouldly;
using Volo.Abp.Domain.Repositories;
using Xunit;

namespace Restaurant.Inventory.Tests.DomainServices;

/// <summary>
/// bkz. REST-341 (spec 0003, CB-8) - replay koruması hammadde tanımında yalnız tüketim hesabını
/// etkileyen değişikliğe (<see cref="IngredientDefinition.ConsumptionChangedAt"/>) bakar.
/// <c>LastModificationTime</c> stok kartı her değiştiğinde ABP tarafından ilerletildiği için her satış
/// "merkezde tanım değişti" görünüyor ve şubenin sonraki siparişi kalıcı reddediliyordu.
/// </summary>
public class IngredientDefinitionConsumptionChange_Tests : InventoryIntegrationTestBase
{
    private readonly IIngredientAppService _ingredientAppService;
    private readonly IRepository<IngredientDefinition, Guid> _definitionRepository;
    private readonly InventoryManager _inventoryManager;
    private readonly ICurrentOrganizationUnit _currentOu;

    public IngredientDefinitionConsumptionChange_Tests()
    {
        _ingredientAppService = GetRequiredService<IIngredientAppService>();
        _definitionRepository = GetRequiredService<IRepository<IngredientDefinition, Guid>>();
        _inventoryManager = GetRequiredService<InventoryManager>();
        _currentOu = GetRequiredService<ICurrentOrganizationUnit>();
    }

    [Fact]
    public async Task Stok_hareketi_tuketim_degisikligi_sayilmamali()
    {
        var created = await CreateAsync(withGram: false);

        await WithUnitOfWorkAsync(() =>
            _inventoryManager.AddStockAsync(created.Id, 5m, "kg", StockTransactionType.Purchase, unitCost: 10m));
        await WithUnitOfWorkAsync(async () =>
            await _inventoryManager.ConsumeStockAsync(created.Id, 2m, "kg", StockTransactionType.Sale));

        (await ConsumptionChangedAtAsync(created.IngredientDefinitionId)).ShouldBeNull();
    }

    [Fact]
    public async Task Birim_donusumu_eklemek_tuketim_degisikligi_sayilmali()
    {
        var created = await CreateAsync(withGram: false);

        await WithUnitOfWorkAsync(() => _ingredientAppService.AddUnitConversionAsync(
            created.Id, new CreateIngredientUnitConversionDto { UnitCode = "g" }));

        (await ConsumptionChangedAtAsync(created.IngredientDefinitionId)).ShouldNotBeNull();
    }

    [Fact]
    public async Task Birim_donusumu_silmek_tuketim_degisikligi_sayilmali()
    {
        var created = await CreateAsync(withGram: true);

        await WithUnitOfWorkAsync(() => _ingredientAppService.RemoveUnitConversionAsync(created.Id, "g"));

        (await ConsumptionChangedAtAsync(created.IngredientDefinitionId)).ShouldNotBeNull();
    }

    /// <summary>
    /// Form birim dönüşümlerini her kaydedişte silip yeniden ekler; dönüşümler aynıysa işaretlenmez.
    /// Yoksa merkezdeki her malzeme formu kaydı kutunun satışlarını reddettirirdi.
    /// </summary>
    [Fact]
    public async Task Ayni_donusumlerle_form_kaydi_tuketim_degisikligi_sayilmamali()
    {
        var created = await CreateAsync(withGram: true);

        await WithUnitOfWorkAsync(() => _ingredientAppService.UpdateAsync(created.Id, Update(created, "Yeni ad", Gram())));

        (await ConsumptionChangedAtAsync(created.IngredientDefinitionId)).ShouldBeNull();
    }

    /// <summary>
    /// Veritabanı katsayıyı kendi ölçeğiyle geri verir (1000 → 1000.000000); yeniden eklenen dönüşümün
    /// katsayısı farklı ölçekte olabilir. Aynı değer "değişti" sayılmamalı.
    /// </summary>
    [Theory]
    [InlineData("g", "kg", null)]   // standart metrik: katsayı 1000 hesaplanır
    [InlineData("kg", "pcs", 25)]   // elle girilmiş katsayı
    public async Task Ayni_degerli_donusumlerle_form_kaydi_olcek_farkina_ragmen_degisiklik_sayilmamali(
        string baseUnit, string unitCode, int? factor)
    {
        var conversions = new List<CreateIngredientUnitConversionDto>
        {
            new() { UnitCode = unitCode, ConversionFactor = factor, IsForPurchase = true, IsForRecipe = true }
        };
        var created = await CreateAsync(baseUnit, conversions);

        await WithUnitOfWorkAsync(() => _ingredientAppService.UpdateAsync(created.Id, Update(created, "Yeni ad", conversions)));

        (await ConsumptionChangedAtAsync(created.IngredientDefinitionId)).ShouldBeNull();
    }

    [Fact]
    public async Task Donusumu_degisen_form_kaydi_tuketim_degisikligi_sayilmali()
    {
        var created = await CreateAsync(withGram: true);

        await WithUnitOfWorkAsync(() => _ingredientAppService.UpdateAsync(created.Id, Update(created, created.Name)));

        (await ConsumptionChangedAtAsync(created.IngredientDefinitionId)).ShouldNotBeNull();
    }

    private Task<IngredientDto> CreateAsync(bool withGram)
        => CreateAsync("kg", withGram ? Gram() : new List<CreateIngredientUnitConversionDto>());

    private async Task<IngredientDto> CreateAsync(string baseUnit, List<CreateIngredientUnitConversionDto> conversions)
    {
        _currentOu.Change(Guid.NewGuid());
        IngredientDto created = null!;
        await WithUnitOfWorkAsync(async () => created = await _ingredientAppService.CreateAsync(new CreateIngredientDto
        {
            Name = "Tüketim " + Guid.NewGuid().ToString("N")[..6],
            Code = "TKT-" + Guid.NewGuid().ToString("N")[..6],
            BaseUnitCode = baseUnit,
            UnitCost = 10m,
            Currency = "TRY",
            UnitConversions = conversions
        }));
        (await ConsumptionChangedAtAsync(created.IngredientDefinitionId)).ShouldBeNull(); // oluşturma işaretlemez
        return created;
    }

    private static List<CreateIngredientUnitConversionDto> Gram() =>
        new() { new CreateIngredientUnitConversionDto { UnitCode = "g", IsForPurchase = true, IsForRecipe = true } };

    private static UpdateIngredientDto Update(IngredientDto created, string name,
        List<CreateIngredientUnitConversionDto>? conversions = null) => new()
    {
        Name = name,
        UnitCost = created.UnitCost,
        Currency = created.Currency,
        ReorderPoint = created.ReorderPoint,
        WastePercentage = created.WastePercentage,
        UnitConversions = conversions ?? new List<CreateIngredientUnitConversionDto>()
    };

    private async Task<DateTime?> ConsumptionChangedAtAsync(Guid definitionId)
    {
        DateTime? value = null;
        await WithUnitOfWorkAsync(async () =>
            value = (await _definitionRepository.GetAsync(definitionId)).ConsumptionChangedAt);
        return value;
    }
}
