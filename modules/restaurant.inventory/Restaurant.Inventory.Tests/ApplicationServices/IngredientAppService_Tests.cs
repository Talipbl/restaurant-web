using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Restaurant.Inventory.DTOs;
using Restaurant.Inventory.Entities;
using Restaurant.Inventory.Services;
using Restaurant.Shared.Data;
using Shouldly;
using Volo.Abp;
using Volo.Abp.Domain.Entities;
using Volo.Abp.Domain.Repositories;
using Xunit;

namespace Restaurant.Inventory.Tests.ApplicationServices;

public class IngredientAppService_Tests : InventoryIntegrationTestBase
{
    private readonly IIngredientAppService _ingredientAppService;
    private readonly IRepository<Ingredient, Guid> _ingredientRepository;
    private readonly ICurrentOrganizationUnit _currentOu;

    public IngredientAppService_Tests()
    {
        _ingredientAppService = GetRequiredService<IIngredientAppService>();
        _ingredientRepository = GetRequiredService<IRepository<Ingredient, Guid>>();
        _currentOu = GetRequiredService<ICurrentOrganizationUnit>();

        // CreateAsync artık bir OU seçili olmasını zorunlu kılıyor (Product modülüyle aynı desen);
        // OU izolasyonunu özel olarak test etmeyen testler için varsayılan bir OU seçili tutuluyor.
        _currentOu.Change(Guid.NewGuid());
    }

    #region Create

    [Fact]
    public async Task Should_Create_Ingredient_When_Input_Is_Valid()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var dto = await _ingredientAppService.CreateAsync(NewIngredient("Tomato", "ING-TOM"));

            dto.ShouldNotBeNull();
            dto.Id.ShouldNotBe(Guid.Empty);
            dto.Name.ShouldBe("Tomato");
            dto.Code.ShouldBe("ING-TOM");
            dto.BaseUnitCode.ShouldBe("kg");
            dto.IsActive.ShouldBeTrue();
        });
    }

    [Fact]
    public async Task Should_Throw_When_Creating_Ingredient_With_Duplicate_Code()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            await _ingredientAppService.CreateAsync(NewIngredient("First", "DUP-ING"));

            var exception = await Assert.ThrowsAsync<BusinessException>(async () =>
            {
                await _ingredientAppService.CreateAsync(NewIngredient("Second", "DUP-ING"));
            });

            exception.Code.ShouldBe("Inventory:DuplicateIngredientCode");
        });
    }

    [Fact]
    public async Task Should_Throw_When_Creating_Ingredient_With_Unsupported_BaseUnit()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var input = NewIngredient("Bad Unit", "ING-BADUNIT");
            input.BaseUnitCode = "xyz";

            var exception = await Assert.ThrowsAsync<BusinessException>(async () =>
            {
                await _ingredientAppService.CreateAsync(input);
            });

            exception.Code.ShouldBe("Inventory:InvalidUnit");
        });
    }

    [Fact]
    public async Task Should_Create_Ingredient_With_Unit_Conversions()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var input = NewIngredient("Flour", "ING-FLOUR");
            input.UnitConversions = new List<CreateIngredientUnitConversionDto>
            {
                new() { UnitCode = "g", ConversionFactor = 0.001m, IsForPurchase = true, IsForRecipe = true }
            };

            var dto = await _ingredientAppService.CreateAsync(input);

            dto.UnitConversions.ShouldNotBeNull();
            dto.UnitConversions.Count.ShouldBe(1);
            dto.UnitConversions[0].UnitCode.ShouldBe("g");
        });
    }

    #endregion

    #region Get / GetList / Lookup

    [Fact]
    public async Task Should_Get_Ingredient_By_Id()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var created = await _ingredientAppService.CreateAsync(NewIngredient("Gettable", "ING-GET"));

            var fetched = await _ingredientAppService.GetAsync(created.Id);

            fetched.Id.ShouldBe(created.Id);
            fetched.Name.ShouldBe("Gettable");
        });
    }

    [Fact]
    public async Task Should_Throw_EntityNotFoundException_When_Ingredient_Does_Not_Exist()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var exception = await Record.ExceptionAsync(async () =>
            {
                await _ingredientAppService.GetAsync(Guid.NewGuid());
            });

            exception.ShouldNotBeNull();
            exception.ShouldBeAssignableTo<EntityNotFoundException>();
        });
    }

    [Fact]
    public async Task Should_Filter_List_By_IsActive()
    {
        // Not: Her ingredient AYRI bir WithUnitOfWorkAsync bloğunda oluşturuluyor. IngredientAppService
        // ortak (static) UnitOfMeasure.Kilogram gibi önceden tanımlı örnekleri kullanıyor; aynı DbContext
        // içinde bu paylaşılan value object'i birden fazla ingredient'a bağlamak EF Core'un owned-type
        // change tracker'ında "key alanı değiştirilemez" hatasına yol açıyor.
        var active = await WithUnitOfWorkAsync(async () =>
            await _ingredientAppService.CreateAsync(NewIngredient("Active Ing", "ING-ACT")));

        var inactive = await WithUnitOfWorkAsync(async () =>
            await _ingredientAppService.CreateAsync(NewIngredient("Inactive Ing", "ING-INACT")));

        await WithUnitOfWorkAsync(async () =>
        {
            await _ingredientAppService.DeactivateAsync(inactive.Id);

            var result = await _ingredientAppService.GetListAsync(new GetIngredientListDto { IsActive = true });

            result.Items.ShouldContain(i => i.Id == active.Id);
            result.Items.ShouldNotContain(i => i.Id == inactive.Id);
        });
    }

    [Fact]
    public async Task Should_Filter_List_By_IsBelowReorderPoint()
    {
        var lowStockDto = NewIngredient("Low Stock", "ING-LOW");
        lowStockDto.ReorderPoint = 100;
        var lowStock = await WithUnitOfWorkAsync(async () => await _ingredientAppService.CreateAsync(lowStockDto));

        var wellStockedDto = NewIngredient("Well Stocked", "ING-WELL");
        wellStockedDto.ReorderPoint = 0;
        await WithUnitOfWorkAsync(async () => await _ingredientAppService.CreateAsync(wellStockedDto));

        await WithUnitOfWorkAsync(async () =>
        {
            var result = await _ingredientAppService.GetListAsync(new GetIngredientListDto { IsBelowReorderPoint = true });

            result.Items.ShouldContain(i => i.Id == lowStock.Id);
        });
    }

    [Fact]
    public async Task Should_Get_Lookup_With_Active_Ingredients_Only()
    {
        var active = await WithUnitOfWorkAsync(async () =>
            await _ingredientAppService.CreateAsync(NewIngredient("Lookup Active", "ING-LKPA")));

        var inactive = await WithUnitOfWorkAsync(async () =>
            await _ingredientAppService.CreateAsync(NewIngredient("Lookup Inactive", "ING-LKPI")));

        await WithUnitOfWorkAsync(async () =>
        {
            await _ingredientAppService.DeactivateAsync(inactive.Id);

            var lookup = await _ingredientAppService.GetLookupAsync();

            lookup.ShouldContain(i => i.Id == active.Id);
            lookup.ShouldNotContain(i => i.Id == inactive.Id);
        });
    }

    #endregion

    #region Update

    [Fact]
    public async Task Should_Update_Ingredient_Fields()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var created = await _ingredientAppService.CreateAsync(NewIngredient("Original", "ING-UPD"));

            var updated = await _ingredientAppService.UpdateAsync(created.Id, new UpdateIngredientDto
            {
                Name = "Updated Name",
                UnitCost = 12.5m,
                Currency = "TRY",
                ReorderPoint = 5,
                WastePercentage = 10
            });

            updated.Name.ShouldBe("Updated Name");
            updated.UnitCost.ShouldBe(12.5m);
            updated.ReorderPoint.ShouldBe(5);
        });
    }

    #endregion

    #region Delete / Activate / Deactivate

    [Fact]
    public async Task Should_Delete_Ingredient()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var created = await _ingredientAppService.CreateAsync(NewIngredient("To Delete", "ING-DEL"));

            await _ingredientAppService.DeleteAsync(created.Id);

            var exists = await _ingredientRepository.AnyAsync(i => i.Id == created.Id);
            exists.ShouldBeFalse();
        });
    }

    [Fact]
    public async Task Should_Activate_And_Deactivate_Ingredient()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var created = await _ingredientAppService.CreateAsync(NewIngredient("Togglable", "ING-TOG"));

            var deactivated = await _ingredientAppService.DeactivateAsync(created.Id);
            deactivated.IsActive.ShouldBeFalse();

            var reactivated = await _ingredientAppService.ActivateAsync(created.Id);
            reactivated.IsActive.ShouldBeTrue();
        });
    }

    #endregion

    #region Bilinen hatalar (RED - şu anki kodda başarısız olması beklenir)

    /// <summary>
    /// CreateIngredientDto.WastePercentage [Range(0, 100)] ile 100 dahil kabul ediyor, ancak
    /// Ingredient.SetWasteRate wasteRate &gt;= 100 durumunda yakalanmamış bir ArgumentException
    /// fırlatıyor (temiz bir BusinessException yerine) - istemciye 500 olarak yansır.
    /// Bu test şu anki kodda BAŞARISIZ olması beklenir.
    /// </summary>
    [Fact]
    public async Task Should_Throw_BusinessException_Not_Unhandled_Exception_When_WastePercentage_Is_100()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var input = NewIngredient("Edge Waste", "ING-EDGEWASTE");
            input.WastePercentage = 100;

            var exception = await Record.ExceptionAsync(async () =>
            {
                await _ingredientAppService.CreateAsync(input);
            });

            exception.ShouldNotBeNull();
            exception.ShouldBeOfType<BusinessException>();
        });
    }

    /// <summary>
    /// IngredientAppService.CreateAsync hiçbir yerde ingredient.OrganizationUnitId set etmiyor
    /// (ICurrentOrganizationUnit enjekte edilmemiş); oluşturulan tüm ingredient'lar Guid.Empty
    /// OU ile kaydediliyor. Bu, WebDbContext'teki OU filtresi devredeyken ingredient'ların
    /// hiçbir şubede görünmemesine yol açar.
    /// Bu test şu anki kodda BAŞARISIZ olması beklenir.
    /// </summary>
    [Fact]
    public async Task Should_Set_OrganizationUnitId_From_Current_Organization_Unit_On_Create()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var expectedOuId = Guid.NewGuid();
            _currentOu.Change(expectedOuId);

            var created = await _ingredientAppService.CreateAsync(NewIngredient("OU Ingredient", "ING-OU"));

            var entity = await _ingredientRepository.GetAsync(created.Id);
            entity.OrganizationUnitId.ShouldBe(expectedOuId);
        });
    }

    #endregion

    #region Helpers

    private static CreateIngredientDto NewIngredient(string name, string code, decimal unitCost = 10m)
    {
        return new CreateIngredientDto
        {
            Name = name,
            Code = code,
            BaseUnitCode = "kg",
            UnitCost = unitCost,
            Currency = "TRY",
            ReorderPoint = 0,
            WastePercentage = 0
        };
    }

    #endregion
}
