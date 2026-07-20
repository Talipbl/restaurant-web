using Microsoft.AspNetCore.Authorization;
using Restaurant.Inventory.DTOs;
using Restaurant.Inventory.Entities;
using Restaurant.Inventory.Permissions;
using Restaurant.Shared.Data;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Volo.Abp;
using Volo.Abp.Application.Dtos;
using Volo.Abp.Application.Services;
using Volo.Abp.Domain.Repositories;

namespace Restaurant.Inventory.Services
{
    public class IngredientAppService : AppService, IIngredientAppService
    {
        private readonly IRepository<Ingredient, Guid> _ingredientRepository;
        private readonly ICurrentOrganizationUnit _currentOu;

        public IngredientAppService(
            IRepository<Ingredient, Guid> ingredientRepository,
            ICurrentOrganizationUnit currentOu)
        {
            _ingredientRepository = ingredientRepository;
            _currentOu = currentOu;
        }

        public async Task<IngredientDto> GetAsync(Guid id)
        {
            var ingredient = await _ingredientRepository.GetAsync(id);
            return MapToIngredientDto(ingredient);
        }

        public async Task<PagedResultDto<IngredientDto>> GetListAsync(GetIngredientListDto input)
        {
            var query = await _ingredientRepository.GetQueryableAsync();

            // Filters
            if (input.IsActive.HasValue)
            {
                query = query.Where(i => i.IsActive == input.IsActive.Value);
            }

            if (input.IsBelowReorderPoint.HasValue && input.IsBelowReorderPoint.Value)
            {
                query = query.Where(i => i.CurrentStock <= i.ReorderPoint);
            }

            if (!string.IsNullOrWhiteSpace(input.Filter))
            {
                query = query.Where(i =>
                    i.Name.Contains(input.Filter) ||
                    i.Code.Contains(input.Filter));
            }

            // Count
            var totalCount = query.Count();

            // Sorting
            if (!string.IsNullOrWhiteSpace(input.Sorting))
            {
                // Simple sorting (Name, Code, CurrentStock)
                query = input.Sorting switch
                {
                    "Name" => query.OrderBy(i => i.Name),
                    "Name DESC" => query.OrderByDescending(i => i.Name),
                    "Code" => query.OrderBy(i => i.Code),
                    "CurrentStock" => query.OrderBy(i => i.CurrentStock),
                    "CurrentStock DESC" => query.OrderByDescending(i => i.CurrentStock),
                    _ => query.OrderBy(i => i.Name)
                };
            }
            else
            {
                query = query.OrderBy(i => i.Name);
            }

            // Paging
            query = query.Skip(input.SkipCount).Take(input.MaxResultCount);

            var ingredients = query.ToList();

            var dtos = ingredients.Select(MapToIngredientDto).ToList();

            return new PagedResultDto<IngredientDto>(totalCount, dtos);
        }

        public async Task<List<IngredientLookupDto>> GetLookupAsync()
        {
            var query = await _ingredientRepository.GetQueryableAsync();
            var ingredients = query
                .Where(i => i.IsActive)
                .OrderBy(i => i.Name)
                .ToList();

            return ObjectMapper.Map<List<Ingredient>, List<IngredientLookupDto>>(ingredients);
        }

        [Authorize(Policy = InventoryPermissions.Ingredients.Create)]
        public async Task<IngredientDto> CreateAsync(CreateIngredientDto input)
        {
            if (!_currentOu.Id.HasValue)
            {
                throw new BusinessException("Shared:OrganizationUnit:CurrentNotSelected")
                    .WithData("Header", "X-OrganizationUnitId");
            }

            // Code unique kontrolü
            if (await _ingredientRepository.AnyAsync(i => i.Code == input.Code))
            {
                throw new BusinessException(
                    code: "Inventory:DuplicateIngredientCode",
                    message: $"Ingredient with code '{input.Code}' already exists"
                );
            }

            // Base unit oluştur
            var baseUnit = CreateUnitOfMeasure(input.BaseUnitCode);

            // Ingredient oluştur
            var ingredient = new Ingredient(
                GuidGenerator.Create(),
                input.Name,
                input.Code,
                baseUnit,
                input.UnitCost,
                input.Currency
            );

            ingredient.OrganizationUnitId = _currentOu.Id.Value;
            ingredient.SetDescription(input.Description);
            ingredient.SetReorderPoint(input.ReorderPoint);
            ingredient.SetTargetStockLevel(input.TargetStockLevel);
            ingredient.SetPreferredSupplier(input.PreferredSupplierId);
            ingredient.SetLeadTime(input.LeadTimeDays);
            ingredient.SetWasteRate(input.WastePercentage);

            // Unit conversions ekle
            if (input.UnitConversions != null && input.UnitConversions.Any())
            {
                foreach (var conversionDto in input.UnitConversions)
                {
                    var alternativeUnit = CreateUnitOfMeasure(conversionDto.UnitCode);

                    ingredient.AddUnitConversion(
                        alternativeUnit,
                        conversionDto.ConversionFactor,
                        conversionDto.IsForPurchase,
                        conversionDto.IsForRecipe
                    );
                }
            }

            await _ingredientRepository.InsertAsync(ingredient);

            return MapToIngredientDto(ingredient);
        }

        [Authorize(Policy = InventoryPermissions.Ingredients.Update)]
        public async Task<IngredientDto> UpdateAsync(Guid id, UpdateIngredientDto input)
        {
            var ingredient = await _ingredientRepository.GetAsync(id);

            // Temel bilgileri güncelle
            ingredient.SetName(input.Name);
            ingredient.SetDescription(input.Description);
            ingredient.SetUnitCost(input.UnitCost, input.Currency);
            ingredient.SetReorderPoint(input.ReorderPoint);
            ingredient.SetTargetStockLevel(input.TargetStockLevel);
            ingredient.SetPreferredSupplier(input.PreferredSupplierId);
            ingredient.SetLeadTime(input.LeadTimeDays);
            ingredient.SetWasteRate(input.WastePercentage);

            // Unit conversions güncelle (basit yaklaşım: clear + add)
            // Not: Mevcut conversion'ları korumak isterseniz daha sofistike bir yaklaşım gerekir
            if (input.UnitConversions != null)
            {
                // Mevcut conversion'ları temizle
                var existingConversions = ingredient.UnitConversions.ToList();
                foreach (var existing in existingConversions)
                {
                    ingredient.RemoveUnitConversion(existing.AlternativeUnit.Code);
                }

                // Yenileri ekle
                foreach (var conversionDto in input.UnitConversions)
                {
                    var alternativeUnit = CreateUnitOfMeasure(conversionDto.UnitCode);

                    ingredient.AddUnitConversion(
                        alternativeUnit,
                        conversionDto.ConversionFactor,
                        conversionDto.IsForPurchase,
                        conversionDto.IsForRecipe
                    );
                }
            }

            await _ingredientRepository.UpdateAsync(ingredient);

            return MapToIngredientDto(ingredient);
        }

        [Authorize(Policy = InventoryPermissions.Ingredients.Delete)]
        public async Task DeleteAsync(Guid id)
        {
            // Soft delete (ABP otomatik yapar)
            await _ingredientRepository.DeleteAsync(id);
        }

        [Authorize(Policy = InventoryPermissions.Ingredients.Activate)]
        public async Task<IngredientDto> ActivateAsync(Guid id)
        {
            var ingredient = await _ingredientRepository.GetAsync(id);
            ingredient.Activate();
            await _ingredientRepository.UpdateAsync(ingredient);

            return MapToIngredientDto(ingredient);
        }

        [Authorize(Policy = InventoryPermissions.Ingredients.Deactivate)]
        public async Task<IngredientDto> DeactivateAsync(Guid id)
        {
            var ingredient = await _ingredientRepository.GetAsync(id);
            ingredient.Deactivate();
            await _ingredientRepository.UpdateAsync(ingredient);

            return MapToIngredientDto(ingredient);
        }

        [Authorize(Policy = InventoryPermissions.Ingredients.Update)]
        public async Task<IngredientDto> AddUnitConversionAsync(Guid id, CreateIngredientUnitConversionDto input)
        {
            var ingredient = await _ingredientRepository.GetAsync(id);

            var alternativeUnit = CreateUnitOfMeasure(input.UnitCode);

            ingredient.AddUnitConversion(
                alternativeUnit,
                input.ConversionFactor,
                input.IsForPurchase,
                input.IsForRecipe
            );

            await _ingredientRepository.UpdateAsync(ingredient);

            return MapToIngredientDto(ingredient);
        }

        [Authorize(Policy = InventoryPermissions.Ingredients.Update)]
        public async Task<IngredientDto> RemoveUnitConversionAsync(Guid id, string unitCode)
        {
            var ingredient = await _ingredientRepository.GetAsync(id);

            ingredient.RemoveUnitConversion(unitCode);

            await _ingredientRepository.UpdateAsync(ingredient);

            return MapToIngredientDto(ingredient);
        }

        /* ========================================
         * PRIVATE HELPERS
         * ======================================== */

        private IngredientDto MapToIngredientDto(Ingredient ingredient)
        {
            return ObjectMapper.Map<Ingredient, IngredientDto>(ingredient);
        }

        private UnitOfMeasure CreateUnitOfMeasure(string unitCode)
        {
            // Predefined units
            return unitCode.ToLowerInvariant() switch
            {
                "kg" => UnitOfMeasure.Kilogram,
                "g" => UnitOfMeasure.Gram,
                "lt" => UnitOfMeasure.Liter,
                "ml" => UnitOfMeasure.Milliliter,
                "pcs" => UnitOfMeasure.Piece,
                _ => throw new BusinessException(
                    code: "Inventory:InvalidUnit",
                    message: $"Unit '{unitCode}' is not supported. Supported units: kg, g, lt, ml, pcs"
                )
            };
        }
    }
}
