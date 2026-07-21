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
    /// IngredientDefinition, isim/kod/temel birim/birim dönüşümü gibi tenant geneli tanım
    /// bilgilerini taşır (eskiden Ingredient üzerindeydi). Şubeye özel stok/maliyet
    /// senaryoları için bkz. IngredientRepository_Tests.
    /// </summary>
    public class IngredientDefinitionRepository_Tests : InventoryIntegrationTestBase
    {
        private readonly IRepository<IngredientDefinition, Guid> _definitionRepository;

        public IngredientDefinitionRepository_Tests()
        {
            _definitionRepository = GetRequiredService<IRepository<IngredientDefinition, Guid>>();
        }

        [Fact]
        public async Task Should_Create_IngredientDefinition_Successfully()
        {
            var id = Guid.NewGuid();
            var definition = new IngredientDefinition(
                id,
                "Tomato",
                "TOM-001",
                new UnitOfMeasure("kg", "Kilogram", UnitType.Weight)
            );
            definition.SetDescription("Fresh red tomatoes");

            var result = await WithUnitOfWorkAsync(async () =>
            {
                return await _definitionRepository.InsertAsync(definition);
            });

            result.ShouldNotBeNull();
            result.Id.ShouldBe(id);
            result.Name.ShouldBe("Tomato");
            result.Code.ShouldBe("TOM-001");
            result.BaseUnit.Code.ShouldBe("kg");
        }

        [Fact]
        public async Task Should_Create_IngredientDefinition_With_Unit_Conversions()
        {
            var id = Guid.NewGuid();
            var definition = new IngredientDefinition(id, "Flour", "FLR-001", new UnitOfMeasure("kg", "Kilogram", UnitType.Weight));
            definition.AddUnitConversion(new UnitOfMeasure("g", "Gram", UnitType.Weight), 0.001m, true, true);

            var result = await WithUnitOfWorkAsync(async () =>
            {
                return await _definitionRepository.InsertAsync(definition);
            });

            result.UnitConversions.ShouldNotBeEmpty();
            result.UnitConversions.Count.ShouldBe(1);
            result.UnitConversions.First().AlternativeUnit.Code.ShouldBe("g");
            result.UnitConversions.First().ConversionFactor.ShouldBe(0.001m);
        }

        [Fact]
        public async Task Should_Search_By_Name_Or_Code()
        {
            await WithUnitOfWorkAsync(async () =>
            {
                var def1 = new IngredientDefinition(Guid.NewGuid(), "Green Tea", "TEA-001", new UnitOfMeasure("kg", "Kilogram", UnitType.Weight));
                var def2 = new IngredientDefinition(Guid.NewGuid(), "Black Tea", "TEA-002", new UnitOfMeasure("kg", "Kilogram", UnitType.Weight));
                await _definitionRepository.InsertAsync(def1);
                await _definitionRepository.InsertAsync(def2);
            });

            var result = await WithUnitOfWorkAsync(async () =>
            {
                var query = await _definitionRepository.GetQueryableAsync();
                return query.Where(d => d.Name.Contains("Tea") || d.Code.Contains("TEA")).ToList();
            });

            result.ShouldNotBeNull();
            result.Count.ShouldBeGreaterThanOrEqualTo(2);
        }

        [Fact]
        public async Task Should_Add_And_Remove_Unit_Conversions()
        {
            var id = Guid.NewGuid();
            await WithUnitOfWorkAsync(async () =>
            {
                var definition = new IngredientDefinition(id, "Honey", "HON-001", new UnitOfMeasure("kg", "Kilogram", UnitType.Weight));
                await _definitionRepository.InsertAsync(definition);
            });

            await WithUnitOfWorkAsync(async () =>
            {
                var definition = await _definitionRepository.GetAsync(id);
                definition.AddUnitConversion(new UnitOfMeasure("g", "Gram", UnitType.Weight), 0.001m, true, true);
                await _definitionRepository.UpdateAsync(definition);
            });

            var result1 = await WithUnitOfWorkAsync(async () => await _definitionRepository.GetAsync(id));
            result1.UnitConversions.Count.ShouldBe(1);

            await WithUnitOfWorkAsync(async () =>
            {
                var definition = await _definitionRepository.GetAsync(id);
                definition.RemoveUnitConversion("g");
                await _definitionRepository.UpdateAsync(definition);
            });

            var result2 = await WithUnitOfWorkAsync(async () => await _definitionRepository.GetAsync(id));
            result2.UnitConversions.Count.ShouldBe(0);
        }

        [Fact]
        public async Task Should_Convert_Units()
        {
            var id = Guid.NewGuid();
            await WithUnitOfWorkAsync(async () =>
            {
                var definition = new IngredientDefinition(id, "Pasta", "PAS-001", new UnitOfMeasure("kg", "Kilogram", UnitType.Weight));
                // 1 kg = 1000 g, so 1 g = 0.001 kg
                definition.AddUnitConversion(new UnitOfMeasure("g", "Gram", UnitType.Weight), 0.001m, true, true);
                await _definitionRepository.InsertAsync(definition);
            });

            await WithUnitOfWorkAsync(async () =>
            {
                var definition = await _definitionRepository.GetAsync(id);

                var inBaseUnit = definition.ConvertToBaseUnit(500, "g");
                inBaseUnit.ShouldBe(0.5m); // 500g = 0.5kg

                var inGrams = definition.ConvertFromBaseUnit(2, "g");
                inGrams.ShouldBe(2000m); // 2kg = 2000g
            });
        }
    }
}
