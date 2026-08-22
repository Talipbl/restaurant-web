using Microsoft.AspNetCore.Authorization;
using Restaurant.Inventory.Entities;
using Restaurant.Products.Dtos;
using Restaurant.Products.Entities;
using Restaurant.Products.Enums;
using Restaurant.Products.Permissions;
using Restaurant.Products.Repositories;
using Restaurant.Shared.Organizations;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Volo.Abp;
using Volo.Abp.Application.Services;
using Volo.Abp.Data;
using Volo.Abp.Domain.Repositories;
using Volo.Abp.Identity;

namespace Restaurant.Products.Services
{
    /// <summary>
    /// bkz. REST-183 - modifier gruplarının (paylaşılan master data) CRUD'u. Options TAM liste
    /// olarak gönderilir, var olanla diff'lenir - Recipe.Items'ın "tüm liste tek seferde" deseniyle
    /// AYNI. ModifierOption BAĞIMSIZ bir aggregate (kendi repository'si, ModifierGroupId FK'sı ile -
    /// ProductVariantPrice İLE AYNI desen, bkz. ModifierOption sınıf üstü açıklaması) - bu yüzden
    /// diff, EF owned-koleksiyon değil NORMAL entity Insert/Update/Delete olarak uygulanır.
    ///
    /// bkz. REST-183b - opsiyonların şubeye özel satış uygunluğu/fiyatı (ModifierOptionOrganizationUnit)
    /// da BURADA yönetiliyor - ayrı bir AppService açılmadı, ProductVariantsAppService'in
    /// GetPricesAsync/SetPriceAsync/DeletePriceAsync İLE AYNI upsert-by-key desenini izliyor.
    /// </summary>
    public class ModifierGroupsAppService : ApplicationService, IModifierGroupsAppService
    {
        private readonly IRepository<ModifierGroup, Guid> _modifierGroupRepository;
        private readonly IModifierOptionRepository _modifierOptionRepository;
        private readonly IRepository<ModifierOptionOrganizationUnit, Guid> _modifierOptionOrganizationUnitRepository;
        private readonly IRepository<IngredientDefinition, Guid> _ingredientDefinitionRepository;
        private readonly IRepository<OrganizationUnit, Guid> _organizationUnitRepository;
        private readonly IDataFilter _dataFilter;

        public ModifierGroupsAppService(
            IRepository<ModifierGroup, Guid> modifierGroupRepository,
            IModifierOptionRepository modifierOptionRepository,
            IRepository<ModifierOptionOrganizationUnit, Guid> modifierOptionOrganizationUnitRepository,
            IRepository<IngredientDefinition, Guid> ingredientDefinitionRepository,
            IRepository<OrganizationUnit, Guid> organizationUnitRepository,
            IDataFilter dataFilter)
        {
            _modifierGroupRepository = modifierGroupRepository;
            _modifierOptionRepository = modifierOptionRepository;
            _modifierOptionOrganizationUnitRepository = modifierOptionOrganizationUnitRepository;
            _ingredientDefinitionRepository = ingredientDefinitionRepository;
            _organizationUnitRepository = organizationUnitRepository;
            _dataFilter = dataFilter;
        }

        public async Task<List<ModifierGroupDto>> GetListAsync()
        {
            var groups = await _modifierGroupRepository.GetListAsync();

            var dtos = new List<ModifierGroupDto>();
            foreach (var group in groups.OrderBy(g => g.DisplayOrder))
            {
                dtos.Add(await MapToDtoAsync(group));
            }

            return dtos;
        }

        public async Task<ModifierGroupDto> GetAsync(Guid id)
        {
            var group = await _modifierGroupRepository.GetAsync(id);
            return await MapToDtoAsync(group);
        }

        [Authorize(Policy = ProductPermissions.Products.Create)]
        public async Task<ModifierGroupDto> CreateAsync(CreateOrUpdateModifierGroupDto input)
        {
            await EnsureCodeIsUniqueAsync(input.Code, excludingId: null);
            EnsureHasAtLeastOneOption(input);

            var group = new ModifierGroup(
                GuidGenerator.Create(),
                input.Name,
                input.Code,
                input.IsRequired,
                (ModifierSelectionType)input.SelectionType,
                input.DisplayOrder);

            await _modifierGroupRepository.InsertAsync(group);

            var createdOptions = new List<ModifierOption>();
            foreach (var option in input.Options)
            {
                var newOption = new ModifierOption(
                    GuidGenerator.Create(),
                    group.Id,
                    option.Name,
                    option.DisplayOrder,
                    MapDeltas(option.IngredientDeltas));

                await _modifierOptionRepository.InsertAsync(newOption);
                createdOptions.Add(newOption);
            }

            return await MapToDtoAsync(group, createdOptions);
        }

        [Authorize(Policy = ProductPermissions.Products.Update)]
        public async Task<ModifierGroupDto> UpdateAsync(Guid id, CreateOrUpdateModifierGroupDto input)
        {
            var group = await _modifierGroupRepository.GetAsync(id);

            await EnsureCodeIsUniqueAsync(input.Code, excludingId: id);
            EnsureHasAtLeastOneOption(input);

            group.SetName(input.Name);
            group.SetCode(input.Code);
            group.SetRequired(input.IsRequired);
            group.SetSelectionType((ModifierSelectionType)input.SelectionType);
            group.SetDisplayOrder(input.DisplayOrder);
            await _modifierGroupRepository.UpdateAsync(group);

            var existingOptions = await _modifierOptionRepository.GetListAsync(o => o.ModifierGroupId == id, includeDetails: true);
            var submittedIds = input.Options.Where(o => o.Id.HasValue).Select(o => o.Id!.Value).ToHashSet();

            foreach (var toRemove in existingOptions.Where(o => !submittedIds.Contains(o.Id)))
            {
                await DeleteOptionBranchSettingsAsync(toRemove.Id);
                await _modifierOptionRepository.DeleteAsync(toRemove);
            }

            var finalOptions = new List<ModifierOption>();
            foreach (var optionInput in input.Options)
            {
                if (optionInput.Id.HasValue)
                {
                    var existing = existingOptions.First(o => o.Id == optionInput.Id.Value);
                    existing.SetName(optionInput.Name);
                    existing.SetDisplayOrder(optionInput.DisplayOrder);
                    await _modifierOptionRepository.ReplaceIngredientDeltasAsync(
                        existing,
                        MapDeltas(optionInput.IngredientDeltas));
                    finalOptions.Add(existing);
                }
                else
                {
                    var newOption = new ModifierOption(
                        GuidGenerator.Create(),
                        group.Id,
                        optionInput.Name,
                        optionInput.DisplayOrder,
                        MapDeltas(optionInput.IngredientDeltas));

                    await _modifierOptionRepository.InsertAsync(newOption);
                    finalOptions.Add(newOption);
                }
            }

            return await MapToDtoAsync(group, finalOptions);
        }

        [Authorize(Policy = ProductPermissions.Products.Delete)]
        public async Task DeleteAsync(Guid id)
        {
            var options = await _modifierOptionRepository.GetListAsync(o => o.ModifierGroupId == id);
            foreach (var option in options)
            {
                await DeleteOptionBranchSettingsAsync(option.Id);
                await _modifierOptionRepository.DeleteAsync(option);
            }

            await _modifierGroupRepository.DeleteAsync(id);
        }

        /// <summary>bkz. REST-183b - FK yok (ModifierOptionOrganizationUnit config'indeki gerekçe), opsiyon silinirken şube satırları elle temizlenir.</summary>
        private async Task DeleteOptionBranchSettingsAsync(Guid modifierOptionId)
        {
            using (_dataFilter.Disable<IMultiOrganizationUnit>())
            {
                var branchSettings = await _modifierOptionOrganizationUnitRepository.GetListAsync(x => x.ModifierOptionId == modifierOptionId);
                foreach (var branchSetting in branchSettings)
                {
                    await _modifierOptionOrganizationUnitRepository.DeleteAsync(branchSetting);
                }
            }
        }

        /// <summary>bkz. REST-183b - ModifierOptionOrganizationUnit IMultiOrganizationUnit uyguluyor; şube yönetimi ambient (current) OU'dan BAĞIMSIZ olmalı, bkz. ProductManager.SetVariantPriceForChannelAsync İLE AYNI desen.</summary>
        [Authorize(Policy = ProductPermissions.Products.Update)]
        public async Task<ModifierOptionOrganizationUnitDto> SetOptionBranchSettingAsync(Guid modifierOptionId, SetModifierOptionBranchSettingDto input)
        {
            await _modifierOptionRepository.GetAsync(modifierOptionId);

            using (_dataFilter.Disable<IMultiOrganizationUnit>())
            {
                var existing = await _modifierOptionOrganizationUnitRepository.FirstOrDefaultAsync(
                    x => x.ModifierOptionId == modifierOptionId && x.OrganizationUnitId == input.OrganizationUnitId);

                if (existing != null)
                {
                    if (input.IsAvailableForSale) existing.Enable(); else existing.Disable();
                    existing.SetExtraCharge(input.ExtraCharge);
                    await _modifierOptionOrganizationUnitRepository.UpdateAsync(existing);
                    return await MapToBranchSettingDtoAsync(existing);
                }

                var created = new ModifierOptionOrganizationUnit(GuidGenerator.Create(), modifierOptionId, input.OrganizationUnitId);
                if (input.IsAvailableForSale) created.Enable();
                created.SetExtraCharge(input.ExtraCharge);
                await _modifierOptionOrganizationUnitRepository.InsertAsync(created);
                return await MapToBranchSettingDtoAsync(created);
            }
        }

        public async Task<List<ModifierOptionOrganizationUnitDto>> GetOptionBranchSettingsAsync(Guid modifierOptionId)
        {
            List<ModifierOptionOrganizationUnit> branchSettings;
            using (_dataFilter.Disable<IMultiOrganizationUnit>())
            {
                branchSettings = await _modifierOptionOrganizationUnitRepository.GetListAsync(x => x.ModifierOptionId == modifierOptionId);
            }

            var dtos = new List<ModifierOptionOrganizationUnitDto>();
            foreach (var branchSetting in branchSettings)
            {
                dtos.Add(await MapToBranchSettingDtoAsync(branchSetting));
            }

            return dtos.OrderBy(d => d.OrganizationUnitName).ToList();
        }

        [Authorize(Policy = ProductPermissions.Products.Update)]
        public async Task DeleteOptionBranchSettingAsync(Guid id)
        {
            using (_dataFilter.Disable<IMultiOrganizationUnit>())
            {
                await _modifierOptionOrganizationUnitRepository.DeleteAsync(id);
            }
        }

        private async Task<ModifierOptionOrganizationUnitDto> MapToBranchSettingDtoAsync(ModifierOptionOrganizationUnit branchSetting)
        {
            var organizationUnit = await _organizationUnitRepository.FindAsync(branchSetting.OrganizationUnitId);

            return new ModifierOptionOrganizationUnitDto
            {
                Id = branchSetting.Id,
                ModifierOptionId = branchSetting.ModifierOptionId,
                OrganizationUnitId = branchSetting.OrganizationUnitId,
                OrganizationUnitName = organizationUnit?.DisplayName ?? string.Empty,
                IsAvailableForSale = branchSetting.IsAvailableForSale,
                ExtraCharge = branchSetting.ExtraCharge
            };
        }

        [Authorize(Policy = ProductPermissions.Products.Update)]
        public async Task<ModifierGroupDto> ActivateAsync(Guid id)
        {
            var group = await _modifierGroupRepository.GetAsync(id);
            group.Activate();
            await _modifierGroupRepository.UpdateAsync(group);
            return await MapToDtoAsync(group);
        }

        [Authorize(Policy = ProductPermissions.Products.Update)]
        public async Task<ModifierGroupDto> DeactivateAsync(Guid id)
        {
            var group = await _modifierGroupRepository.GetAsync(id);
            group.Deactivate();
            await _modifierGroupRepository.UpdateAsync(group);
            return await MapToDtoAsync(group);
        }

        private async Task EnsureCodeIsUniqueAsync(string code, Guid? excludingId)
        {
            var exists = await _modifierGroupRepository.AnyAsync(g => g.Code == code && g.Id != excludingId);
            if (exists)
            {
                throw new BusinessException(ProductErrorCodes.DuplicateModifierGroupCode)
                    .WithData("Code", code);
            }
        }

        private static void EnsureHasAtLeastOneOption(CreateOrUpdateModifierGroupDto input)
        {
            if (input.Options == null || input.Options.Count == 0)
            {
                throw new BusinessException(ProductErrorCodes.ModifierGroupRequiresAtLeastOneOption);
            }
        }

        private static List<ModifierIngredientDelta> MapDeltas(List<CreateOrUpdateModifierIngredientDeltaDto> deltas)
        {
            return (deltas ?? new List<CreateOrUpdateModifierIngredientDeltaDto>())
                .Select(d => new ModifierIngredientDelta(d.IngredientDefinitionId, d.DeltaQuantity, d.UnitCode))
                .ToList();
        }

        private async Task<ModifierGroupDto> MapToDtoAsync(ModifierGroup group, List<ModifierOption>? options = null)
        {
            var dto = new ModifierGroupDto
            {
                Id = group.Id,
                Name = group.Name,
                Code = group.Code,
                IsRequired = group.IsRequired,
                SelectionType = (int)group.SelectionType,
                DisplayOrder = group.DisplayOrder,
                IsActive = group.IsActive
            };

            options ??= await _modifierOptionRepository.GetListAsync(o => o.ModifierGroupId == group.Id, includeDetails: true);

            foreach (var option in options.OrderBy(o => o.DisplayOrder))
            {
                var optionDto = new ModifierOptionDto
                {
                    Id = option.Id,
                    Name = option.Name,
                    DisplayOrder = option.DisplayOrder
                };

                foreach (var delta in option.IngredientDeltas)
                {
                    var definition = await _ingredientDefinitionRepository.FindAsync(delta.IngredientDefinitionId);

                    optionDto.IngredientDeltas.Add(new ModifierIngredientDeltaDto
                    {
                        IngredientDefinitionId = delta.IngredientDefinitionId,
                        IngredientDefinitionName = definition?.Name ?? string.Empty,
                        DeltaQuantity = delta.DeltaQuantity,
                        UnitCode = delta.UnitCode
                    });
                }

                dto.Options.Add(optionDto);
            }

            return dto;
        }
    }
}
