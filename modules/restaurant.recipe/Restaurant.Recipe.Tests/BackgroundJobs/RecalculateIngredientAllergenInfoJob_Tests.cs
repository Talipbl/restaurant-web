using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Restaurant.Inventory;
using Restaurant.Inventory.Entities;
using Restaurant.Recipes.BackgroundJobs;
using Restaurant.Recipes.Dtos;
using Restaurant.Recipes.Services;
using Restaurant.Shared.Data;
using Restaurant.Shared.Organizations;
using Shouldly;
using Volo.Abp.Domain.Repositories;
using Volo.Abp.Identity;
using Xunit;

namespace Restaurant.Recipes.Tests.BackgroundJobs;

/// <summary>
/// bkz. REST-179 - RecalculateIngredientAllergenInfoJob'ın doğrudan/dolaylı (Items VE SubRecipes
/// üzerinden) etkilenen üretim reçetelerini doğru bulup hedef IngredientDefinition'ın
/// AllergenTags/nutrisyon alanlarını doğru türettiğini doğrular. Özellikle REST-202'nin "hem
/// satılan hem malzeme" kalıbındaki (stoklanan ara ürünün bir SONRAKİ reçetede SubRecipe DEĞİL,
/// doğrudan Item olarak kullanılması) zincirleme etkiyi kapsar.
/// </summary>
public class RecalculateIngredientAllergenInfoJob_Tests : RecipeIntegrationTestBase
{
    private readonly IRecipeAppService _recipeAppService;
    private readonly RecalculateIngredientAllergenInfoJob _job;
    private readonly IRepository<Ingredient, Guid> _ingredientRepository;
    private readonly IRepository<IngredientDefinition, Guid> _ingredientDefinitionRepository;
    private readonly ICurrentOrganizationUnit _currentOu;

    private static readonly System.Reflection.PropertyInfo OuCodePropertyInfo =
        typeof(OrganizationUnit).GetProperty(nameof(OrganizationUnit.Code))!;
    private int _nextOuCode = 1;

    public RecalculateIngredientAllergenInfoJob_Tests()
    {
        _recipeAppService = GetRequiredService<IRecipeAppService>();
        _job = GetRequiredService<RecalculateIngredientAllergenInfoJob>();
        _ingredientRepository = GetRequiredService<IRepository<Ingredient, Guid>>();
        _ingredientDefinitionRepository = GetRequiredService<IRepository<IngredientDefinition, Guid>>();
        _currentOu = GetRequiredService<ICurrentOrganizationUnit>();

        var defaultOu = WithUnitOfWorkAsync(() => CreateTestOrganizationUnitAsync("Default Allergen Job Test Branch"))
            .GetAwaiter().GetResult();
        _currentOu.Change(defaultOu.Id);
    }

    [Fact]
    public async Task Should_Derive_AllergenTags_And_Nutrition_For_Recipe_Directly_Using_Raw_Ingredient()
    {
        Guid rawDefinitionId = default, targetDefinitionId = default;

        await WithUnitOfWorkAsync(async () =>
        {
            var raw = await CreateTestIngredientAsync(
                "Allergen Job Raw Flour", "ING-ALLERGENJOB-RAW", unitCost: 1m,
                allergenTags: AllergenType.Gluten, caloriesPerBaseUnit: 4m);

            var targetDefinition = await CreateTestOutputDefinitionAsync("Allergen Job Bread", "ING-ALLERGENJOB-BREAD");

            var recipe = await _recipeAppService.CreateAsync(new CreateRecipeDto
            {
                OutputIngredientDefinitionId = targetDefinition.Id,
                PortionSize = 100,
                PortionUnit = "g",
                Items = new List<CreateRecipeItemDto>
                {
                    new() { IngredientDefinitionId = raw.Id, Quantity = 100, UnitCode = "g" } // 100g * 4 kcal/g = 400 kcal / 100g porsiyon = 4 kcal/g
                }
            });

            rawDefinitionId = raw.Id;
            targetDefinitionId = targetDefinition.Id;
        });

        await WithUnitOfWorkAsync(() => _job.ExecuteAsync(new RecalculateIngredientAllergenInfoJobArgs
        {
            IngredientDefinitionIds = new List<Guid> { rawDefinitionId }
        }));

        await WithUnitOfWorkAsync(async () =>
        {
            var target = await _ingredientDefinitionRepository.GetAsync(targetDefinitionId);
            target.AllergenTags.ShouldBe(AllergenType.Gluten);
            target.CaloriesPerBaseUnit.ShouldBe(4m);
        });
    }

    /// <summary>
    /// Zincir: Un (X, Gluten+kalori) -> S1 (çıktı D1 "Ekmek") -> S2 (D1'i Item olarak kullanır,
    /// SubRecipe DEĞİL - bkz. REST-202 "hem satılan hem malzeme" kalıbı), çıktı D2 "Sandviç Ekmeği".
    /// X değiştiğinde TEK job çalışmasında hem D1 hem D2 doğru güncellenmeli - bu, BFS'in yalnızca
    /// GetListBySubRecipeIdAsync ile değil GetListByIngredientDefinitionIdAsync ile de yukarı
    /// yürümesi GEREKTİĞİNİ doğrular (D1'in D2'de Item olarak kullanılması).
    /// </summary>
    [Fact]
    public async Task Should_Propagate_Through_Item_Referenced_Stocked_Intermediate_Chain_In_Correct_Order()
    {
        Guid rawXId = default, d2Id = default;

        await WithUnitOfWorkAsync(async () =>
        {
            var rawX = await CreateTestIngredientAsync(
                "Allergen Chain Flour", "ING-ALLERGENCHAIN-X", unitCost: 1m,
                allergenTags: AllergenType.Gluten, caloriesPerBaseUnit: 4m);

            var d1 = await CreateTestOutputDefinitionAsync("Allergen Chain Bread D1", "ING-ALLERGENCHAIN-D1");

            var s1 = await _recipeAppService.CreateAsync(new CreateRecipeDto
            {
                OutputIngredientDefinitionId = d1.Id,
                PortionSize = 100,
                PortionUnit = "g",
                Items = new List<CreateRecipeItemDto>
                {
                    new() { IngredientDefinitionId = rawX.Id, Quantity = 100, UnitCode = "g" }
                }
            });

            var d2 = await CreateTestOutputDefinitionAsync("Allergen Chain Sandwich Bread D2", "ING-ALLERGENCHAIN-D2");

            // bkz. sınıf dokümanı: D1 burada bir SubRecipe DEĞİL, doğrudan bir Item olarak kullanılıyor.
            var s2 = await _recipeAppService.CreateAsync(new CreateRecipeDto
            {
                OutputIngredientDefinitionId = d2.Id,
                PortionSize = 50,
                PortionUnit = "g",
                Items = new List<CreateRecipeItemDto>
                {
                    new() { IngredientDefinitionId = d1.Id, Quantity = 50, UnitCode = "g" }
                }
            });

            rawXId = rawX.Id;
            d2Id = d2.Id;
        });

        await WithUnitOfWorkAsync(() => _job.ExecuteAsync(new RecalculateIngredientAllergenInfoJobArgs
        {
            IngredientDefinitionIds = new List<Guid> { rawXId }
        }));

        await WithUnitOfWorkAsync(async () =>
        {
            // D2, D1'i (50g) kullanıyor; D1'in 100g'ı 400 kcal (4 kcal/g) taşıyor - job AYNI
            // çalışmada D1'i ÖNCE güncellediği için D2'nin hesabı D1'in GÜNCEL değerini okumalı:
            // 50g * 4 kcal/g = 200 kcal / 50g porsiyon = 4 kcal/g, tags = Gluten (miras).
            var d2 = await _ingredientDefinitionRepository.GetAsync(d2Id);
            d2.AllergenTags.ShouldBe(AllergenType.Gluten);
            d2.CaloriesPerBaseUnit.ShouldBe(4m);
        });
    }

    [Fact]
    public async Task Should_Recompute_When_Recipe_Structure_Changes_Via_RecipeIds_Seed()
    {
        Guid recipeId = default, targetDefinitionId = default;

        await WithUnitOfWorkAsync(async () =>
        {
            var raw = await CreateTestIngredientAsync(
                "Allergen Job Recipe Seed Ingredient", "ING-ALLERGENJOB-SEED", unitCost: 1m,
                allergenTags: AllergenType.Milk, caloriesPerBaseUnit: 2m);

            var targetDefinition = await CreateTestOutputDefinitionAsync("Allergen Job Seed Output", "ING-ALLERGENJOB-SEEDOUT");

            var recipe = await _recipeAppService.CreateAsync(new CreateRecipeDto
            {
                OutputIngredientDefinitionId = targetDefinition.Id,
                PortionSize = 10,
                PortionUnit = "g",
                Items = new List<CreateRecipeItemDto>
                {
                    new() { IngredientDefinitionId = raw.Id, Quantity = 10, UnitCode = "g" }
                }
            });

            recipeId = recipe.Id;
            targetDefinitionId = targetDefinition.Id;
        });

        await WithUnitOfWorkAsync(() => _job.ExecuteAsync(new RecalculateIngredientAllergenInfoJobArgs
        {
            RecipeIds = new List<Guid> { recipeId }
        }));

        await WithUnitOfWorkAsync(async () =>
        {
            var target = await _ingredientDefinitionRepository.GetAsync(targetDefinitionId);
            target.AllergenTags.ShouldBe(AllergenType.Milk);
            target.CaloriesPerBaseUnit.ShouldBe(2m);
        });
    }

    #region Helpers

    private async Task<IngredientDefinition> CreateTestIngredientAsync(
        string name,
        string code,
        decimal unitCost,
        AllergenType allergenTags = AllergenType.None,
        decimal? caloriesPerBaseUnit = null,
        string currency = "TRY")
    {
        var baseUnit = new UnitOfMeasure("g", "Gram", UnitType.Weight);
        var definition = new IngredientDefinition(Guid.NewGuid(), name, code, baseUnit);
        definition.SetAllergenInfo(allergenTags, caloriesPerBaseUnit, null, null, null);
        await _ingredientDefinitionRepository.InsertAsync(definition, autoSave: true);

        var stock = new Ingredient(Guid.NewGuid(), definition.Id, unitCost, currency, wasteRate: 0);
        if (_currentOu.Id.HasValue)
        {
            stock.OrganizationUnitId = _currentOu.Id.Value;
        }
        await _ingredientRepository.InsertAsync(stock, autoSave: true);

        return definition;
    }

    /// <summary>Bir üretim reçetesinin çıktısı olacak tanım - stok kaydına gerek yok, yalnızca tanımın kendisi.</summary>
    private async Task<IngredientDefinition> CreateTestOutputDefinitionAsync(string name, string code)
    {
        var baseUnit = new UnitOfMeasure("g", "Gram", UnitType.Weight);
        var definition = new IngredientDefinition(Guid.NewGuid(), name, code, baseUnit);
        return await _ingredientDefinitionRepository.InsertAsync(definition, autoSave: true);
    }

    private async Task<OrganizationUnit> CreateTestOrganizationUnitAsync(string displayName = "Test Branch")
    {
        var ou = new OrganizationUnit(Guid.NewGuid(), displayName);
        OuCodePropertyInfo.SetValue(ou, (_nextOuCode++).ToString());
        return await GetRequiredService<IRepository<OrganizationUnit, Guid>>().InsertAsync(ou, autoSave: true);
    }

    #endregion
}
