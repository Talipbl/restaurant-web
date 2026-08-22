using Restaurant.Products.Dtos;
using Restaurant.Products.Entities;
using Restaurant.Products.Services;
using Shouldly;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Volo.Abp;
using Xunit;

namespace Restaurant.Products.Tests.ApplicationServices;

/// <summary>
/// bkz. REST-183 - modifier gruplarının CRUD'u. Options TAM liste olarak gönderilir ve AppService
/// var olanla diff'ler (ekle/güncelle/sil) - testler bu diff davranışını doğrular.
/// </summary>
public class ModifierGroupsAppService_Tests : ProductIntegrationTestBase
{
    private readonly IModifierGroupsAppService _modifierGroupsAppService;

    public ModifierGroupsAppService_Tests()
    {
        _modifierGroupsAppService = GetRequiredService<IModifierGroupsAppService>();
    }

    private static CreateOrUpdateModifierGroupDto NewGroupDto(string name = "Ekstra Malzemeler", string? code = null, bool isRequired = false, int selectionType = 2)
    {
        return new CreateOrUpdateModifierGroupDto
        {
            Name = name,
            Code = code ?? $"MG-{Guid.NewGuid():N}".Substring(0, 15),
            IsRequired = isRequired,
            SelectionType = selectionType,
            Options = new List<CreateOrUpdateModifierOptionDto>
            {
                new() { Name = "Ekstra Peynir" }
            }
        };
    }

    [Fact]
    public async Task Should_Create_ModifierGroup_With_Options()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var dto = NewGroupDto();

            var created = await _modifierGroupsAppService.CreateAsync(dto);

            created.Name.ShouldBe("Ekstra Malzemeler");
            created.Options.Count.ShouldBe(1);
            created.Options[0].Name.ShouldBe("Ekstra Peynir");
        });
    }

    [Fact]
    public async Task Should_Create_ModifierGroup_With_IngredientDelta()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var dto = NewGroupDto();
            dto.Options[0].IngredientDeltas.Add(new CreateOrUpdateModifierIngredientDeltaDto
            {
                IngredientDefinitionId = Guid.NewGuid(),
                DeltaQuantity = 1m,
                UnitCode = "pcs"
            });

            var created = await _modifierGroupsAppService.CreateAsync(dto);

            created.Options.Single().IngredientDeltas.ShouldHaveSingleItem();
        });
    }

    [Fact]
    public async Task Should_Throw_When_Creating_With_Duplicate_Code()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var code = $"MG-DUP-{Guid.NewGuid():N}".Substring(0, 15);
            await _modifierGroupsAppService.CreateAsync(NewGroupDto(code: code));

            var exception = await Assert.ThrowsAsync<BusinessException>(async () =>
                await _modifierGroupsAppService.CreateAsync(NewGroupDto(code: code)));

            exception.Code.ShouldBe(ProductErrorCodes.DuplicateModifierGroupCode);
        });
    }

    [Fact]
    public async Task Should_Throw_When_Creating_Without_Any_Option()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var dto = NewGroupDto();
            dto.Options = new List<CreateOrUpdateModifierOptionDto>();

            var exception = await Assert.ThrowsAsync<BusinessException>(async () =>
                await _modifierGroupsAppService.CreateAsync(dto));

            exception.Code.ShouldBe(ProductErrorCodes.ModifierGroupRequiresAtLeastOneOption);
        });
    }

    [Fact]
    public async Task UpdateAsync_Should_Add_Update_And_Remove_Options_Per_Submitted_List()
    {
        ModifierGroupDto created = null!;
        await WithUnitOfWorkAsync(async () =>
        {
            created = await _modifierGroupsAppService.CreateAsync(NewGroupDto());
        });

        await WithUnitOfWorkAsync(async () =>
        {
            var existingOptionId = created.Options[0].Id;

            var updateDto = NewGroupDto(name: "Güncellenmiş Grup", code: created.Code);
            updateDto.Options = new List<CreateOrUpdateModifierOptionDto>
            {
                new() { Id = existingOptionId, Name = "Bol Peynir" }, // güncelle
                new() { Name = "Ekstra Sos" } // yeni (Id yok)
            };

            var updated = await _modifierGroupsAppService.UpdateAsync(created.Id, updateDto);

            updated.Name.ShouldBe("Güncellenmiş Grup");
            updated.Options.Count.ShouldBe(2);
            updated.Options.ShouldContain(o => o.Id == existingOptionId && o.Name == "Bol Peynir");
            updated.Options.ShouldContain(o => o.Name == "Ekstra Sos");
        });
    }

    [Fact]
    public async Task UpdateAsync_Should_Add_IngredientDelta_To_Existing_Option()
    {
        ModifierGroupDto created = null!;
        await WithUnitOfWorkAsync(async () =>
        {
            created = await _modifierGroupsAppService.CreateAsync(NewGroupDto());
        });

        await WithUnitOfWorkAsync(async () =>
        {
            var updateDto = NewGroupDto(code: created.Code);
            updateDto.Options = new List<CreateOrUpdateModifierOptionDto>
            {
                new()
                {
                    Id = created.Options[0].Id,
                    Name = created.Options[0].Name,
                    IngredientDeltas = new List<CreateOrUpdateModifierIngredientDeltaDto>
                    {
                        new()
                        {
                            IngredientDefinitionId = Guid.NewGuid(),
                            DeltaQuantity = 1m,
                            UnitCode = "pcs"
                        }
                    }
                }
            };

            var updated = await _modifierGroupsAppService.UpdateAsync(created.Id, updateDto);

            updated.Options.Single().IngredientDeltas.ShouldHaveSingleItem();
            updated.Options.Single().IngredientDeltas.Single().UnitCode.ShouldBe("pcs");
        });
    }

    [Fact]
    public async Task UpdateAsync_Should_Remove_Option_Not_Present_In_Submitted_List()
    {
        ModifierGroupDto created = null!;
        await WithUnitOfWorkAsync(async () =>
        {
            var dto = NewGroupDto();
            dto.Options.Add(new CreateOrUpdateModifierOptionDto { Name = "Ekstra Sos" });
            created = await _modifierGroupsAppService.CreateAsync(dto);
            created.Options.Count.ShouldBe(2);
        });

        await WithUnitOfWorkAsync(async () =>
        {
            var remainingOptionId = created.Options[0].Id;
            var updateDto = NewGroupDto(code: created.Code);
            updateDto.Options = new List<CreateOrUpdateModifierOptionDto>
            {
                new() { Id = remainingOptionId, Name = created.Options[0].Name }
            };

            var updated = await _modifierGroupsAppService.UpdateAsync(created.Id, updateDto);

            updated.Options.Count.ShouldBe(1);
            updated.Options[0].Id.ShouldBe(remainingOptionId);
        });
    }

    [Fact]
    public async Task Should_Delete_ModifierGroup()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var created = await _modifierGroupsAppService.CreateAsync(NewGroupDto());

            await _modifierGroupsAppService.DeleteAsync(created.Id);

            var list = await _modifierGroupsAppService.GetListAsync();
            list.ShouldNotContain(g => g.Id == created.Id);
        });
    }

    [Fact]
    public async Task Should_Activate_And_Deactivate_ModifierGroup()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var created = await _modifierGroupsAppService.CreateAsync(NewGroupDto());

            var deactivated = await _modifierGroupsAppService.DeactivateAsync(created.Id);
            deactivated.IsActive.ShouldBeFalse();

            var reactivated = await _modifierGroupsAppService.ActivateAsync(created.Id);
            reactivated.IsActive.ShouldBeTrue();
        });
    }

    /// <summary>
    /// bkz. REST-183b - fiyat/satış uygunluğu artık şubeye özel (ModifierOptionOrganizationUnit),
    /// SetOptionBranchSettingAsync upsert davranışı ProductVariantsAppService.SetPriceAsync İLE AYNI desen.
    /// </summary>
    [Fact]
    public async Task SetOptionBranchSettingAsync_Should_Upsert_By_OrganizationUnitId()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var group = await _modifierGroupsAppService.CreateAsync(NewGroupDto());
            var optionId = group.Options[0].Id;
            var ouId = Guid.NewGuid();

            var created = await _modifierGroupsAppService.SetOptionBranchSettingAsync(optionId, new SetModifierOptionBranchSettingDto
            {
                OrganizationUnitId = ouId,
                IsAvailableForSale = true,
                ExtraCharge = 15m
            });

            created.IsAvailableForSale.ShouldBeTrue();
            created.ExtraCharge.ShouldBe(15m);

            var updated = await _modifierGroupsAppService.SetOptionBranchSettingAsync(optionId, new SetModifierOptionBranchSettingDto
            {
                OrganizationUnitId = ouId,
                IsAvailableForSale = false,
                ExtraCharge = 20m
            });

            updated.Id.ShouldBe(created.Id); // ikinci çağrı yeni satır AÇMAZ
            updated.IsAvailableForSale.ShouldBeFalse();
            updated.ExtraCharge.ShouldBe(20m);

            var settings = await _modifierGroupsAppService.GetOptionBranchSettingsAsync(optionId);
            settings.Count.ShouldBe(1);
        });
    }

    [Fact]
    public async Task DeleteOptionBranchSettingAsync_Should_Remove_Branch_Setting()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var group = await _modifierGroupsAppService.CreateAsync(NewGroupDto());
            var optionId = group.Options[0].Id;

            var created = await _modifierGroupsAppService.SetOptionBranchSettingAsync(optionId, new SetModifierOptionBranchSettingDto
            {
                OrganizationUnitId = Guid.NewGuid(),
                IsAvailableForSale = true,
                ExtraCharge = 10m
            });

            await _modifierGroupsAppService.DeleteOptionBranchSettingAsync(created.Id);

            var settings = await _modifierGroupsAppService.GetOptionBranchSettingsAsync(optionId);
            settings.ShouldBeEmpty();
        });
    }
}
