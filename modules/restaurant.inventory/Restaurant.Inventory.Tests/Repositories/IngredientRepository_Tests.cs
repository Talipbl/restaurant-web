using Restaurant.Inventory.Entities;
using Shouldly;
using System;
using System.Linq;
using System.Threading.Tasks;
using Volo.Abp.Domain.Repositories;
using Xunit;

namespace Restaurant.Inventory.Tests.Repositories
{
    /// <summary>
    /// Ingredient artık bir IngredientDefinition'ın şubeye özel stok/maliyet kaydı.
    /// İsim/kod/temel birim/birim dönüşümü ile ilgili senaryolar için bkz.
    /// IngredientDefinitionRepository_Tests.
    /// </summary>
    public class IngredientRepository_Tests : InventoryIntegrationTestBase
    {
        private readonly IRepository<Ingredient, Guid> _ingredientRepository;
        private readonly IRepository<IngredientDefinition, Guid> _definitionRepository;

        public IngredientRepository_Tests()
        {
            _ingredientRepository = GetRequiredService<IRepository<Ingredient, Guid>>();
            _definitionRepository = GetRequiredService<IRepository<IngredientDefinition, Guid>>();
        }

        private async Task<IngredientDefinition> CreateTestDefinitionAsync(
            string name = "Test Ingredient",
            string code = "TEST-ING",
            UnitOfMeasure? baseUnit = null)
        {
            var definition = new IngredientDefinition(
                Guid.NewGuid(),
                name,
                code,
                baseUnit ?? new UnitOfMeasure("kg", "Kilogram", UnitType.Weight)
            );
            return await _definitionRepository.InsertAsync(definition, autoSave: true);
        }

        #region Create Tests

        [Fact]
        public async Task Should_Create_Ingredient_Successfully()
        {
            var ingredientId = Guid.NewGuid();

            var result = await WithUnitOfWorkAsync(async () =>
            {
                var definition = await CreateTestDefinitionAsync("Tomato", "TOM-001");

                var ingredient = new Ingredient(ingredientId, definition.Id, 5.50m, "TRY");
                ingredient.SetReorderPoint(10);
                ingredient.SetTargetStockLevel(50);

                return await _ingredientRepository.InsertAsync(ingredient);
            });

            result.ShouldNotBeNull();
            result.Id.ShouldBe(ingredientId);
            result.UnitCost.ShouldBe(5.50m);
            result.Currency.ShouldBe("TRY");
            result.IsActive.ShouldBeTrue();
        }

        #endregion

        #region Read Tests

        [Fact]
        public async Task Should_Get_Ingredient_By_Id()
        {
            var ingredientId = Guid.NewGuid();
            await WithUnitOfWorkAsync(async () =>
            {
                var definition = await CreateTestDefinitionAsync("Onion", "ONI-001");
                var ingredient = new Ingredient(ingredientId, definition.Id, 2.30m, "TRY");
                await _ingredientRepository.InsertAsync(ingredient);
            });

            var result = await WithUnitOfWorkAsync(async () =>
            {
                return await _ingredientRepository.GetAsync(ingredientId);
            });

            result.ShouldNotBeNull();
            result.Id.ShouldBe(ingredientId);
            result.UnitCost.ShouldBe(2.30m);
        }

        [Fact]
        public async Task Should_Get_All_Ingredients()
        {
            await WithUnitOfWorkAsync(async () =>
            {
                var def1 = await CreateTestDefinitionAsync("Salt", "SAL-001");
                var def2 = await CreateTestDefinitionAsync("Pepper", "PEP-001");

                await _ingredientRepository.InsertAsync(new Ingredient(Guid.NewGuid(), def1.Id, 1.50m, "TRY"));
                await _ingredientRepository.InsertAsync(new Ingredient(Guid.NewGuid(), def2.Id, 8.00m, "TRY"));
            });

            var result = await WithUnitOfWorkAsync(async () =>
            {
                return await _ingredientRepository.GetListAsync();
            });

            result.ShouldNotBeNull();
            result.Count.ShouldBeGreaterThanOrEqualTo(2);
        }

        [Fact]
        public async Task Should_Filter_Active_Ingredients()
        {
            await WithUnitOfWorkAsync(async () =>
            {
                var activeDef = await CreateTestDefinitionAsync("Sugar", "SUG-001");
                var activeIngredient = new Ingredient(Guid.NewGuid(), activeDef.Id, 4.00m, "TRY");

                var inactiveDef = await CreateTestDefinitionAsync("Old Salt", "SAL-002");
                var inactiveIngredient = new Ingredient(Guid.NewGuid(), inactiveDef.Id, 1.00m, "TRY");
                inactiveIngredient.Deactivate();

                await _ingredientRepository.InsertAsync(activeIngredient);
                await _ingredientRepository.InsertAsync(inactiveIngredient);
            });

            var result = await WithUnitOfWorkAsync(async () =>
            {
                var query = await _ingredientRepository.GetQueryableAsync();
                return query.Where(i => i.IsActive).ToList();
            });

            result.ShouldNotBeNull();
            result.All(i => i.IsActive).ShouldBeTrue();
        }

        [Fact]
        public async Task Should_Filter_Ingredients_Below_Reorder_Point()
        {
            Guid lowStockDefId = default;

            await WithUnitOfWorkAsync(async () =>
            {
                var lowStockDef = await CreateTestDefinitionAsync("Milk", "MIL-001", new UnitOfMeasure("lt", "Litre", UnitType.Volume));
                lowStockDefId = lowStockDef.Id;
                var lowStockIngredient = new Ingredient(Guid.NewGuid(), lowStockDef.Id, 3.50m, "TRY");
                lowStockIngredient.SetReorderPoint(20);
                lowStockIngredient.AdjustStock(5, "Initial stock");

                var normalStockDef = await CreateTestDefinitionAsync("Water", "WAT-001", new UnitOfMeasure("lt", "Litre", UnitType.Volume));
                var normalStockIngredient = new Ingredient(Guid.NewGuid(), normalStockDef.Id, 0.50m, "TRY");
                normalStockIngredient.SetReorderPoint(10);
                normalStockIngredient.AdjustStock(50, "Initial stock");

                await _ingredientRepository.InsertAsync(lowStockIngredient);
                await _ingredientRepository.InsertAsync(normalStockIngredient);
            });

            var result = await WithUnitOfWorkAsync(async () =>
            {
                var query = await _ingredientRepository.GetQueryableAsync();
                return query.Where(i => i.CurrentStock <= i.ReorderPoint).ToList();
            });

            result.ShouldNotBeNull();
            result.ShouldContain(i => i.IngredientDefinitionId == lowStockDefId);
        }

        #endregion

        #region Update Tests

        [Fact]
        public async Task Should_Update_Ingredient_Successfully()
        {
            var ingredientId = Guid.NewGuid();
            await WithUnitOfWorkAsync(async () =>
            {
                var definition = await CreateTestDefinitionAsync("Butter", "BUT-001");
                var ingredient = new Ingredient(ingredientId, definition.Id, 10.00m, "TRY");
                await _ingredientRepository.InsertAsync(ingredient);
            });

            await WithUnitOfWorkAsync(async () =>
            {
                var ingredient = await _ingredientRepository.GetAsync(ingredientId);
                ingredient.SetUnitCost(12.50m, "TRY");
                await _ingredientRepository.UpdateAsync(ingredient);
            });

            var result = await WithUnitOfWorkAsync(async () =>
            {
                return await _ingredientRepository.GetAsync(ingredientId);
            });

            result.UnitCost.ShouldBe(12.50m);
        }

        [Fact]
        public async Task Should_Update_Ingredient_Stock_Level()
        {
            var ingredientId = Guid.NewGuid();
            await WithUnitOfWorkAsync(async () =>
            {
                var definition = await CreateTestDefinitionAsync("Rice", "RIC-001");
                var ingredient = new Ingredient(ingredientId, definition.Id, 6.00m, "TRY");
                ingredient.AdjustStock(100, "Initial stock");
                await _ingredientRepository.InsertAsync(ingredient);
            });

            await WithUnitOfWorkAsync(async () =>
            {
                var ingredient = await _ingredientRepository.GetAsync(ingredientId);
                ingredient.AdjustStock(-20, "Usage for cooking");
                await _ingredientRepository.UpdateAsync(ingredient);
            });

            var result = await WithUnitOfWorkAsync(async () =>
            {
                return await _ingredientRepository.GetAsync(ingredientId);
            });

            result.CurrentStock.ShouldBe(80);
        }

        [Fact]
        public async Task Should_Activate_Ingredient()
        {
            var ingredientId = Guid.NewGuid();
            await WithUnitOfWorkAsync(async () =>
            {
                var definition = await CreateTestDefinitionAsync("Olive Oil", "OLI-001", new UnitOfMeasure("lt", "Litre", UnitType.Volume));
                var ingredient = new Ingredient(ingredientId, definition.Id, 25.00m, "TRY");
                ingredient.Deactivate();
                await _ingredientRepository.InsertAsync(ingredient);
            });

            await WithUnitOfWorkAsync(async () =>
            {
                var ingredient = await _ingredientRepository.GetAsync(ingredientId);
                ingredient.Activate();
                await _ingredientRepository.UpdateAsync(ingredient);
            });

            var result = await WithUnitOfWorkAsync(async () =>
            {
                return await _ingredientRepository.GetAsync(ingredientId);
            });

            result.IsActive.ShouldBeTrue();
        }

        [Fact]
        public async Task Should_Deactivate_Ingredient()
        {
            var ingredientId = Guid.NewGuid();
            await WithUnitOfWorkAsync(async () =>
            {
                var definition = await CreateTestDefinitionAsync("Vinegar", "VIN-001", new UnitOfMeasure("lt", "Litre", UnitType.Volume));
                var ingredient = new Ingredient(ingredientId, definition.Id, 3.00m, "TRY");
                await _ingredientRepository.InsertAsync(ingredient);
            });

            await WithUnitOfWorkAsync(async () =>
            {
                var ingredient = await _ingredientRepository.GetAsync(ingredientId);
                ingredient.Deactivate();
                await _ingredientRepository.UpdateAsync(ingredient);
            });

            var result = await WithUnitOfWorkAsync(async () =>
            {
                return await _ingredientRepository.GetAsync(ingredientId);
            });

            result.IsActive.ShouldBeFalse();
        }

        #endregion

        #region Delete Tests

        [Fact]
        public async Task Should_Delete_Ingredient()
        {
            var ingredientId = Guid.NewGuid();
            await WithUnitOfWorkAsync(async () =>
            {
                var definition = await CreateTestDefinitionAsync("Old Spice", "SPI-999");
                var ingredient = new Ingredient(ingredientId, definition.Id, 10.00m, "TRY");
                await _ingredientRepository.InsertAsync(ingredient);
            });

            await WithUnitOfWorkAsync(async () =>
            {
                await _ingredientRepository.DeleteAsync(ingredientId);
            });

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
            var ingredientId = Guid.NewGuid();
            await WithUnitOfWorkAsync(async () =>
            {
                var definition = await CreateTestDefinitionAsync("Chicken", "CHI-001");
                var ingredient = new Ingredient(ingredientId, definition.Id, 20.00m, "TRY");
                ingredient.AdjustStock(10, "Initial stock");
                await _ingredientRepository.InsertAsync(ingredient);
            });

            await WithUnitOfWorkAsync(async () =>
            {
                var ingredient = await _ingredientRepository.GetAsync(ingredientId);
                var totalValue = ingredient.CalculateTotalValue();
                totalValue.ShouldBe(200.00m); // 10 kg * 20 TRY
            });
        }

        [Fact]
        public async Task Should_Check_If_Below_Reorder_Point()
        {
            var ingredientId = Guid.NewGuid();
            await WithUnitOfWorkAsync(async () =>
            {
                var definition = await CreateTestDefinitionAsync("Eggs", "EGG-001", new UnitOfMeasure("pcs", "Adet", UnitType.Count));
                var ingredient = new Ingredient(ingredientId, definition.Id, 0.50m, "TRY");
                ingredient.SetReorderPoint(30);
                ingredient.AdjustStock(20, "Initial stock");
                await _ingredientRepository.InsertAsync(ingredient);
            });

            await WithUnitOfWorkAsync(async () =>
            {
                var ingredient = await _ingredientRepository.GetAsync(ingredientId);
                ingredient.IsBelowReorderPoint().ShouldBeTrue();
            });
        }

        [Fact]
        public async Task Should_Adjust_Stock_In_Different_Unit_Using_Definition_Conversion()
        {
            var ingredientId = Guid.NewGuid();
            await WithUnitOfWorkAsync(async () =>
            {
                var definition = await CreateTestDefinitionAsync("Coffee", "COF-001");
                // 1 kg = 1000 g
                definition.AddUnitConversion(new UnitOfMeasure("g", "Gram", UnitType.Weight), 0.001m, true, true);
                await _definitionRepository.UpdateAsync(definition, autoSave: true);

                var ingredient = new Ingredient(ingredientId, definition.Id, 50.00m, "TRY");
                ingredient.AdjustStock(5, "Initial stock"); // 5 kg
                await _ingredientRepository.InsertAsync(ingredient);
            });

            await WithUnitOfWorkAsync(async () =>
            {
                var ingredient = await _ingredientRepository.GetAsync(ingredientId);
                var definition = await _definitionRepository.GetAsync(ingredient.IngredientDefinitionId);

                // Add 2000g (2kg) - dönüşüm artık IngredientDefinition üzerinden yapılıyor
                var quantityInBase = definition.ConvertToBaseUnit(2000, "g");
                ingredient.AdjustStock(quantityInBase, "Purchase");
                await _ingredientRepository.UpdateAsync(ingredient);
            });

            var result = await WithUnitOfWorkAsync(async () =>
            {
                return await _ingredientRepository.GetAsync(ingredientId);
            });

            result.CurrentStock.ShouldBe(7); // 5 + 2 = 7 kg
        }

        #endregion
    }
}
