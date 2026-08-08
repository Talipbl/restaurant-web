using System;
using Restaurant.Inventory.Entities;
using Restaurant.Inventory.Services;
using Shouldly;
using Xunit;

namespace Restaurant.Inventory.Tests.DomainServices;

/// <summary>
/// OrderSuggestionCalculator saf/durumsuz bir yardımcı sınıf (bkz. REST-162) - DB/DI gerektirmez,
/// bu yüzden InventoryIntegrationTestBase'e ihtiyaç duymadan doğrudan test edilir.
/// </summary>
public class OrderSuggestionCalculator_Tests
{
    private static IngredientDefinition CreateDefinition()
    {
        return new IngredientDefinition(Guid.NewGuid(), "Un", "ING-CALC-FLOUR", UnitOfMeasure.Kilogram);
    }

    private static IngredientDefinition CreateDefinitionWithSackPurchaseUnit()
    {
        var definition = CreateDefinition();
        definition.AddUnitConversion(new UnitOfMeasure("sack", "25 kg Çuval", UnitType.Weight), conversionFactor: 25, isForPurchase: true);
        return definition;
    }

    private static Ingredient CreateIngredient(decimal currentStock, decimal reorderPoint, decimal? targetStockLevel = null)
    {
        var ingredient = new Ingredient(Guid.NewGuid(), Guid.NewGuid(), unitCost: 10m);
        ingredient.AdjustStock(currentStock, "seed");
        ingredient.SetReorderPoint(reorderPoint);
        ingredient.SetTargetStockLevel(targetStockLevel);
        return ingredient;
    }

    [Fact]
    public void Should_Use_TargetStockLevel_When_Defined_Ignoring_Consumption_Parameters()
    {
        var ingredient = CreateIngredient(currentStock: 20, reorderPoint: 10, targetStockLevel: 100);

        // Tüketim hızı/tedarik süresi/emniyet günü ne olursa olsun (bilerek anlamsız değerler
        // verildi) TargetStockLevel tanımlıysa yalnızca Ingredient.CalculateSuggestedOrderQuantity()
        // ile TUTARLI kalınmalı - iki farklı mantık üretilmemeli (bkz. REST-162).
        var result = OrderSuggestionCalculator.CalculateBaseSuggestedQuantity(
            ingredient, dailyConsumptionRate: 999, effectiveLeadTimeDays: 999, safetyStockDays: 999);

        result.ShouldBe(ingredient.CalculateSuggestedOrderQuantity());
        result.ShouldBe(80m); // 100 - 20
    }

    [Fact]
    public void Should_Use_Consumption_Formula_When_TargetStockLevel_Not_Defined()
    {
        var ingredient = CreateIngredient(currentStock: 30, reorderPoint: 50);

        // 10/gün * (5 + 3) + 50 - 30 = 80 + 20 = 100
        var result = OrderSuggestionCalculator.CalculateBaseSuggestedQuantity(
            ingredient, dailyConsumptionRate: 10, effectiveLeadTimeDays: 5, safetyStockDays: 3);

        result.ShouldBe(100m);
    }

    [Fact]
    public void Should_Return_Zero_When_Result_Is_Not_Positive()
    {
        var ingredient = CreateIngredient(currentStock: 500, reorderPoint: 50);

        var result = OrderSuggestionCalculator.CalculateBaseSuggestedQuantity(
            ingredient, dailyConsumptionRate: 1, effectiveLeadTimeDays: 1, safetyStockDays: 0);

        result.ShouldBe(0m);
    }

    [Fact]
    public void Should_Round_Up_To_Purchase_Unit()
    {
        var definition = CreateDefinitionWithSackPurchaseUnit();

        // 7.3 kg / 25 kg-çuval = 0.292 çuval -> yukarı yuvarlanınca 1 çuval (bkz. REST-162 örneği)
        var (purchaseQuantity, baseEquivalent) = OrderSuggestionCalculator.RoundToPurchaseUnit(
            definition, baseQuantity: 7.3m, purchaseUnitCode: "sack", minimumOrderQuantity: null);

        purchaseQuantity.ShouldBe(1m);
        baseEquivalent.ShouldBe(25m);
    }

    [Fact]
    public void Should_Raise_To_MinimumOrderQuantity_When_Rounded_Result_Is_Below_It()
    {
        var definition = CreateDefinitionWithSackPurchaseUnit();

        var (purchaseQuantity, baseEquivalent) = OrderSuggestionCalculator.RoundToPurchaseUnit(
            definition, baseQuantity: 7.3m, purchaseUnitCode: "sack", minimumOrderQuantity: 2m);

        purchaseQuantity.ShouldBe(2m);
        baseEquivalent.ShouldBe(50m);
    }

    [Fact]
    public void Should_Not_Round_When_Purchase_Unit_Equals_Base_Unit_And_Quantity_Is_Whole()
    {
        var definition = CreateDefinition();

        var (purchaseQuantity, baseEquivalent) = OrderSuggestionCalculator.RoundToPurchaseUnit(
            definition, baseQuantity: 42m, purchaseUnitCode: "kg", minimumOrderQuantity: null);

        purchaseQuantity.ShouldBe(42m);
        baseEquivalent.ShouldBe(42m);
    }
}
