using Restaurant.Inventory.Entities;
using Shouldly;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using Volo.Abp.Domain.Repositories;
using Xunit;

namespace Restaurant.Inventory.Tests.Repositories
{
    public class IngredientRepository_Tests : InventoryIntegrationTestBase
    {
        private readonly IRepository<Ingredient, Guid> _ingredientRepository;

        public IngredientRepository_Tests()
        {
            _ingredientRepository = GetRequiredService<IRepository<Ingredient, Guid>>();
        }

        #region Create Tests

        [Fact]
        public async Task Should_Create_Ingredient_Successfully()
        {
            // Arrange
            var ingredientId = Guid.NewGuid();
            var ingredient = new Ingredient(
                ingredientId,
                "Tomato",
                "TOM-001",
                new UnitOfMeasure("kg", "Kilogram", UnitType.Weight),
                5.50m,
                "TRY"
            );
            ingredient.SetDescription("Fresh red tomatoes");
            ingredient.SetReorderPoint(10);
            ingredient.SetTargetStockLevel(50);

            // Act
            var result = await WithUnitOfWorkAsync(async () =>
            {
                return await _ingredientRepository.InsertAsync(ingredient);
            });

            // Assert
            result.ShouldNotBeNull();
            result.Id.ShouldBe(ingredientId);
            result.Name.ShouldBe("Tomato");
            result.Code.ShouldBe("TOM-001");
            result.UnitCost.ShouldBe(5.50m);
            result.Currency.ShouldBe("TRY");
            result.IsActive.ShouldBeTrue();
        }

        [Fact]
        public async Task Should_Create_Ingredient_With_Unit_Conversions()
        {
            // Arrange
            var ingredientId = Guid.NewGuid();
            var ingredient = new Ingredient(
                ingredientId,
                "Flour",
                "FLR-001",
                new UnitOfMeasure("kg", "Kilogram", UnitType.Weight),
                3.75m,
                "TRY"
            );
            ingredient.AddUnitConversion(new UnitOfMeasure("g", "Gram", UnitType.Weight), 0.001m, true, true);

            // Act
            var result = await WithUnitOfWorkAsync(async () =>
            {
                return await _ingredientRepository.InsertAsync(ingredient);
            });

            // Assert
            result.ShouldNotBeNull();
            result.UnitConversions.ShouldNotBeEmpty();
            result.UnitConversions.Count.ShouldBe(1);
            result.UnitConversions.First().AlternativeUnit.Code.ShouldBe("g");
            result.UnitConversions.First().ConversionFactor.ShouldBe(0.001m);
        }

        #endregion

        #region Read Tests

        [Fact]
        public async Task Should_Get_Ingredient_By_Id()
        {
            // Arrange
            var ingredientId = Guid.NewGuid();
            await WithUnitOfWorkAsync(async () =>
            {
                var ingredient = new Ingredient(
                    ingredientId,
                    "Onion",
                    "ONI-001",
                    new UnitOfMeasure("kg", "Kilogram", UnitType.Weight),
                    2.30m,
                    "TRY"
                );
                await _ingredientRepository.InsertAsync(ingredient);
            });

            // Act
            var result = await WithUnitOfWorkAsync(async () =>
            {
                return await _ingredientRepository.GetAsync(ingredientId);
            });

            // Assert
            result.ShouldNotBeNull();
            result.Id.ShouldBe(ingredientId);
            result.Name.ShouldBe("Onion");
            result.Code.ShouldBe("ONI-001");
        }

        [Fact]
        public async Task Should_Get_All_Ingredients()
        {
            // Arrange
            await WithUnitOfWorkAsync(async () =>
            {
                var ingredient1 = new Ingredient(
                    Guid.NewGuid(),
                    "Salt",
                    "SAL-001",
                    new UnitOfMeasure("kg", "Kilogram", UnitType.Weight),
                    1.50m,
                    "TRY"
                );
                var ingredient2 = new Ingredient(
                    Guid.NewGuid(),
                    "Pepper",
                    "PEP-001",
                    new UnitOfMeasure("kg", "Kilogram", UnitType.Weight),
                    8.00m,
                    "TRY"
                );
                await _ingredientRepository.InsertAsync(ingredient1);
                await _ingredientRepository.InsertAsync(ingredient2);
            });

            // Act
            var result = await WithUnitOfWorkAsync(async () =>
            {
                return await _ingredientRepository.GetListAsync();
            });

            // Assert
            result.ShouldNotBeNull();
            result.Count.ShouldBeGreaterThanOrEqualTo(2);
        }

        [Fact]
        public async Task Should_Filter_Active_Ingredients()
        {
            // Arrange
            await WithUnitOfWorkAsync(async () =>
            {
                var activeIngredient = new Ingredient(
                    Guid.NewGuid(),
                    "Sugar",
                    "SUG-001",
                    new UnitOfMeasure("kg", "Kilogram", UnitType.Weight),
                    4.00m,
                    "TRY"
                );

                var inactiveIngredient = new Ingredient(
                    Guid.NewGuid(),
                    "Old Salt",
                    "SAL-002",
                    new UnitOfMeasure("kg", "Kilogram", UnitType.Weight),
                    1.00m,
                    "TRY"
                );
                inactiveIngredient.Deactivate();

                await _ingredientRepository.InsertAsync(activeIngredient);
                await _ingredientRepository.InsertAsync(inactiveIngredient);
            });

            // Act
            var result = await WithUnitOfWorkAsync(async () =>
            {
                var query = await _ingredientRepository.GetQueryableAsync();
                return query.Where(i => i.IsActive).ToList();
            });

            // Assert
            result.ShouldNotBeNull();
            result.All(i => i.IsActive).ShouldBeTrue();
        }

        [Fact]
        public async Task Should_Check_If_Ingredient_Exists_By_Code()
        {
            // Arrange
            var code = "CHE-001";
            await WithUnitOfWorkAsync(async () =>
            {
                var ingredient = new Ingredient(
                    Guid.NewGuid(),
                    "Cheese",
                    code,
                    new UnitOfMeasure("kg", "Kilogram", UnitType.Weight),
                    15.00m,
                    "TRY"
                );
                await _ingredientRepository.InsertAsync(ingredient);
            });

            // Act
            var exists = await WithUnitOfWorkAsync(async () =>
            {
                return await _ingredientRepository.AnyAsync(i => i.Code == code);
            });

            // Assert
            exists.ShouldBeTrue();
        }

        [Fact]
        public async Task Should_Filter_Ingredients_Below_Reorder_Point()
        {
            // Arrange
            await WithUnitOfWorkAsync(async () =>
            {
                var lowStockIngredient = new Ingredient(
                    Guid.NewGuid(),
                    "Milk",
                    "MIL-001",
                    new UnitOfMeasure("lt", "Litre", UnitType.Volume),
                    3.50m,
                    "TRY"
                );
                lowStockIngredient.SetReorderPoint(20);
                lowStockIngredient.AdjustStock(5, "Initial stock");

                var normalStockIngredient = new Ingredient(
                    Guid.NewGuid(),
                    "Water",
                    "WAT-001",
                    new UnitOfMeasure("lt", "Litre", UnitType.Volume),
                    0.50m,
                    "TRY"
                );
                normalStockIngredient.SetReorderPoint(10);
                normalStockIngredient.AdjustStock(50, "Initial stock");

                await _ingredientRepository.InsertAsync(lowStockIngredient);
                await _ingredientRepository.InsertAsync(normalStockIngredient);
            });

            // Act
            var result = await WithUnitOfWorkAsync(async () =>
            {
                var query = await _ingredientRepository.GetQueryableAsync();
                return query.Where(i => i.CurrentStock <= i.ReorderPoint).ToList();
            });

            // Assert
            result.ShouldNotBeNull();
            result.ShouldContain(i => i.Code == "MIL-001");
        }

        #endregion

        #region Update Tests

        [Fact]
        public async Task Should_Update_Ingredient_Successfully()
        {
            // Arrange
            var ingredientId = Guid.NewGuid();
            await WithUnitOfWorkAsync(async () =>
            {
                var ingredient = new Ingredient(
                    ingredientId,
                    "Butter",
                    "BUT-001",
                    new UnitOfMeasure("kg", "Kilogram", UnitType.Weight),
                    10.00m,
                    "TRY"
                );
                await _ingredientRepository.InsertAsync(ingredient);
            });

            // Act
            await WithUnitOfWorkAsync(async () =>
            {
                var ingredient = await _ingredientRepository.GetAsync(ingredientId);
                ingredient.SetName("Premium Butter");
                ingredient.SetUnitCost(12.50m, "TRY");
                ingredient.SetDescription("High quality butter");
                await _ingredientRepository.UpdateAsync(ingredient);
            });

            // Assert
            var result = await WithUnitOfWorkAsync(async () =>
            {
                return await _ingredientRepository.GetAsync(ingredientId);
            });

            result.Name.ShouldBe("Premium Butter");
            result.UnitCost.ShouldBe(12.50m);
            result.Description.ShouldBe("High quality butter");
        }

        [Fact]
        public async Task Should_Update_Ingredient_Stock_Level()
        {
            // Arrange
            var ingredientId = Guid.NewGuid();
            await WithUnitOfWorkAsync(async () =>
            {
                var ingredient = new Ingredient(
                    ingredientId,
                    "Rice",
                    "RIC-001",
                    new UnitOfMeasure("kg", "Kilogram", UnitType.Weight),
                    6.00m,
                    "TRY"
                );
                ingredient.AdjustStock(100, "Initial stock");
                await _ingredientRepository.InsertAsync(ingredient);
            });

            // Act
            await WithUnitOfWorkAsync(async () =>
            {
                var ingredient = await _ingredientRepository.GetAsync(ingredientId);
                ingredient.AdjustStock(-20, "Usage for cooking");
                await _ingredientRepository.UpdateAsync(ingredient);
            });

            // Assert
            var result = await WithUnitOfWorkAsync(async () =>
            {
                return await _ingredientRepository.GetAsync(ingredientId);
            });

            result.CurrentStock.ShouldBe(80);
        }

        [Fact]
        public async Task Should_Activate_Ingredient()
        {
            // Arrange
            var ingredientId = Guid.NewGuid();
            await WithUnitOfWorkAsync(async () =>
            {
                var ingredient = new Ingredient(
                    ingredientId,
                    "Olive Oil",
                    "OLI-001",
                    new UnitOfMeasure("lt", "Litre", UnitType.Volume),
                    25.00m,
                    "TRY"
                );
                ingredient.Deactivate();
                await _ingredientRepository.InsertAsync(ingredient);
            });

            // Act
            await WithUnitOfWorkAsync(async () =>
            {
                var ingredient = await _ingredientRepository.GetAsync(ingredientId);
                ingredient.Activate();
                await _ingredientRepository.UpdateAsync(ingredient);
            });

            // Assert
            var result = await WithUnitOfWorkAsync(async () =>
            {
                return await _ingredientRepository.GetAsync(ingredientId);
            });

            result.IsActive.ShouldBeTrue();
        }

        [Fact]
        public async Task Should_Deactivate_Ingredient()
        {
            // Arrange
            var ingredientId = Guid.NewGuid();
            await WithUnitOfWorkAsync(async () =>
            {
                var ingredient = new Ingredient(
                    ingredientId,
                    "Vinegar",
                    "VIN-001",
                    new UnitOfMeasure("lt", "Litre", UnitType.Volume),
                    3.00m,
                    "TRY"
                );
                await _ingredientRepository.InsertAsync(ingredient);
            });

            // Act
            await WithUnitOfWorkAsync(async () =>
            {
                var ingredient = await _ingredientRepository.GetAsync(ingredientId);
                ingredient.Deactivate();
                await _ingredientRepository.UpdateAsync(ingredient);
            });

            // Assert
            var result = await WithUnitOfWorkAsync(async () =>
            {
                return await _ingredientRepository.GetAsync(ingredientId);
            });

            result.IsActive.ShouldBeFalse();
        }

        [Fact]
        public async Task Should_Add_And_Remove_Unit_Conversions()
        {
            // Arrange
            var ingredientId = Guid.NewGuid();
            await WithUnitOfWorkAsync(async () =>
            {
                var ingredient = new Ingredient(
                    ingredientId,
                    "Honey",
                    "HON-001",
                    new UnitOfMeasure("kg", "Kilogram", UnitType.Weight),
                    35.00m,
                    "TRY"
                );
                await _ingredientRepository.InsertAsync(ingredient);
            });

            // Act - Add conversion
            await WithUnitOfWorkAsync(async () =>
            {
                var ingredient = await _ingredientRepository.GetAsync(ingredientId);
                ingredient.AddUnitConversion(new UnitOfMeasure("g", "Gram", UnitType.Weight), 0.001m, true, true);
                await _ingredientRepository.UpdateAsync(ingredient);
            });

            // Assert - Check added
            var result1 = await WithUnitOfWorkAsync(async () =>
            {
                return await _ingredientRepository.GetAsync(ingredientId);
            });
            result1.UnitConversions.Count.ShouldBe(1);

            // Act - Remove conversion
            await WithUnitOfWorkAsync(async () =>
            {
                var ingredient = await _ingredientRepository.GetAsync(ingredientId);
                ingredient.RemoveUnitConversion("g");
                await _ingredientRepository.UpdateAsync(ingredient);
            });

            // Assert - Check removed
            var result2 = await WithUnitOfWorkAsync(async () =>
            {
                return await _ingredientRepository.GetAsync(ingredientId);
            });
            result2.UnitConversions.Count.ShouldBe(0);
        }

        #endregion

        #region Delete Tests

        [Fact]
        public async Task Should_Delete_Ingredient()
        {
            // Arrange
            var ingredientId = Guid.NewGuid();
            await WithUnitOfWorkAsync(async () =>
            {
                var ingredient = new Ingredient(
                    ingredientId,
                    "Old Spice",
                    "SPI-999",
                    new UnitOfMeasure("kg", "Kilogram", UnitType.Weight),
                    10.00m,
                    "TRY"
                );
                await _ingredientRepository.InsertAsync(ingredient);
            });

            // Act
            await WithUnitOfWorkAsync(async () =>
            {
                await _ingredientRepository.DeleteAsync(ingredientId);
            });

            // Assert
            var exists = await WithUnitOfWorkAsync(async () =>
            {
                return await _ingredientRepository.FindAsync(ingredientId);
            });

            exists.ShouldBeNull();
        }

        #endregion

        #region Business Logic Tests

        [Fact]
        public async Task Should_Calculate_Total_Value()
        {
            // Arrange
            var ingredientId = Guid.NewGuid();
            await WithUnitOfWorkAsync(async () =>
            {
                var ingredient = new Ingredient(
                    ingredientId,
                    "Chicken",
                    "CHI-001",
                    new UnitOfMeasure("kg", "Kilogram", UnitType.Weight),
                    20.00m,
                    "TRY"
                );
                ingredient.AdjustStock(10, "Initial stock");
                await _ingredientRepository.InsertAsync(ingredient);
            });

            // Act & Assert
            var result = await WithUnitOfWorkAsync(async () =>
            {
                var ingredient = await _ingredientRepository.GetAsync(ingredientId);
                var totalValue = ingredient.CalculateTotalValue();
                totalValue.ShouldBe(200.00m); // 10 kg * 20 TRY
                return ingredient;
            });
        }

        [Fact]
        public async Task Should_Check_If_Below_Reorder_Point()
        {
            // Arrange
            var ingredientId = Guid.NewGuid();
            await WithUnitOfWorkAsync(async () =>
            {
                var ingredient = new Ingredient(
                    ingredientId,
                    "Eggs",
                    "EGG-001",
                    new UnitOfMeasure("pcs", "Adet", UnitType.Count),
                    0.50m,
                    "TRY"
                );
                ingredient.SetReorderPoint(30);
                ingredient.AdjustStock(20, "Initial stock");
                await _ingredientRepository.InsertAsync(ingredient);
            });

            // Act & Assert
            var result = await WithUnitOfWorkAsync(async () =>
            {
                var ingredient = await _ingredientRepository.GetAsync(ingredientId);
                ingredient.IsBelowReorderPoint().ShouldBeTrue();
                return ingredient;
            });
        }

        [Fact]
        public async Task Should_Convert_Units()
        {
            // Arrange
            var ingredientId = Guid.NewGuid();
            await WithUnitOfWorkAsync(async () =>
            {
                var ingredient = new Ingredient(
                    ingredientId,
                    "Pasta",
                    "PAS-001",
                    new UnitOfMeasure("kg", "Kilogram", UnitType.Weight),
                    8.00m,
                    "TRY"
                );
                // 1 kg = 1000 g, so 1 g = 0.001 kg
                ingredient.AddUnitConversion(new UnitOfMeasure("g", "Gram", UnitType.Weight), 0.001m, true, true);
                await _ingredientRepository.InsertAsync(ingredient);
            });

            // Act & Assert
            await WithUnitOfWorkAsync(async () =>
            {
                var ingredient = await _ingredientRepository.GetAsync(ingredientId);

                // Convert 500g to base unit (kg)
                var inBaseUnit = ingredient.ConvertToBaseUnit(500, "g");
                inBaseUnit.ShouldBe(0.5m); // 500g = 0.5kg

                // Convert 2kg from base unit to grams
                var inGrams = ingredient.ConvertFromBaseUnit(2, "g");
                inGrams.ShouldBe(2000m); // 2kg = 2000g
            });
        }

        [Fact]
        public async Task Should_Adjust_Stock_In_Different_Unit()
        {
            // Arrange
            var ingredientId = Guid.NewGuid();
            await WithUnitOfWorkAsync(async () =>
            {
                var ingredient = new Ingredient(
                    ingredientId,
                    "Coffee",
                    "COF-001",
                    new UnitOfMeasure("kg", "Kilogram", UnitType.Weight),
                    50.00m,
                    "TRY"
                );
                // 1 kg = 1000 g
                ingredient.AddUnitConversion(new UnitOfMeasure("g", "Gram", UnitType.Weight), 0.001m, true, true);
                ingredient.AdjustStock(5, "Initial stock"); // 5 kg
                await _ingredientRepository.InsertAsync(ingredient);
            });

            // Act
            await WithUnitOfWorkAsync(async () =>
            {
                var ingredient = await _ingredientRepository.GetAsync(ingredientId);
                // Add 2000g (2kg)
                ingredient.AdjustStockInUnit(2000, "g", "Purchase");
                await _ingredientRepository.UpdateAsync(ingredient);
            });

            // Assert
            var result = await WithUnitOfWorkAsync(async () =>
            {
                return await _ingredientRepository.GetAsync(ingredientId);
            });

            result.CurrentStock.ShouldBe(7); // 5 + 2 = 7 kg
        }

        [Fact]
        public async Task Should_Search_By_Name_Or_Code()
        {
            // Arrange
            await WithUnitOfWorkAsync(async () =>
            {
                var ingredient1 = new Ingredient(
                    Guid.NewGuid(),
                    "Green Tea",
                    "TEA-001",
                    new UnitOfMeasure("kg", "Kilogram", UnitType.Weight),
                    30.00m,
                    "TRY"
                );
                var ingredient2 = new Ingredient(
                    Guid.NewGuid(),
                    "Black Tea",
                    "TEA-002",
                    new UnitOfMeasure("kg", "Kilogram", UnitType.Weight),
                    25.00m,
                    "TRY"
                );
                await _ingredientRepository.InsertAsync(ingredient1);
                await _ingredientRepository.InsertAsync(ingredient2);
            });

            // Act
            var result = await WithUnitOfWorkAsync(async () =>
            {
                var query = await _ingredientRepository.GetQueryableAsync();
                return query.Where(i => i.Name.Contains("Tea") || i.Code.Contains("TEA")).ToList();
            });

            // Assert
            result.ShouldNotBeNull();
            result.Count.ShouldBeGreaterThanOrEqualTo(2);
            result.All(i => i.Name.Contains("Tea") || i.Code.Contains("TEA")).ShouldBeTrue();
        }

        #endregion
    }
}
