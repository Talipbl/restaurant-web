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
using Volo.Abp.Domain.Repositories;
using Volo.Abp.Identity;

namespace Restaurant.Inventory.Services
{
    /// <summary>
    /// Ingredient (stok kaydı) ve tenant geneli IngredientDefinition (tanım) birlikte yönetilir.
    /// CreateAsync/UpdateAsync tek çağrıda hem tanımı hem de o anki şubenin stok kaydını
    /// oluşturur/günceller - istemci tarafında eski (bölünmemiş) API sözleşmesi korunur.
    /// </summary>
    public class IngredientAppService : AppService, IIngredientAppService
    {
        private readonly IRepository<Ingredient, Guid> _ingredientRepository;
        private readonly IRepository<IngredientDefinition, Guid> _definitionRepository;
        private readonly IRepository<OrganizationUnit, Guid> _organizationUnitRepository;
        private readonly ICurrentOrganizationUnit _currentOu;

        public IngredientAppService(
            IRepository<Ingredient, Guid> ingredientRepository,
            IRepository<IngredientDefinition, Guid> definitionRepository,
            IRepository<OrganizationUnit, Guid> organizationUnitRepository,
            ICurrentOrganizationUnit currentOu)
        {
            _ingredientRepository = ingredientRepository;
            _definitionRepository = definitionRepository;
            _organizationUnitRepository = organizationUnitRepository;
            _currentOu = currentOu;
        }

        public async Task<IngredientDto> GetAsync(Guid id)
        {
            var ingredient = await _ingredientRepository.GetAsync(id);
            var definition = await _definitionRepository.GetAsync(ingredient.IngredientDefinitionId);
            return MapToIngredientDto(ingredient, definition);
        }

        public async Task<PagedResultDto<IngredientDto>> GetListAsync(GetIngredientListDto input)
        {
            var ingredientQuery = await _ingredientRepository.GetQueryableAsync();
            var definitionQuery = await _definitionRepository.GetQueryableAsync();

            var query =
                from i in ingredientQuery
                join d in definitionQuery on i.IngredientDefinitionId equals d.Id
                select new { Ingredient = i, Definition = d };

            // Filters
            if (input.IsActive.HasValue)
            {
                query = query.Where(x => x.Ingredient.IsActive == input.IsActive.Value);
            }

            if (input.IsBelowReorderPoint.HasValue && input.IsBelowReorderPoint.Value)
            {
                query = query.Where(x => x.Ingredient.CurrentStock <= x.Ingredient.ReorderPoint);
            }

            if (!string.IsNullOrWhiteSpace(input.Filter))
            {
                query = query.Where(x =>
                    x.Definition.Name.Contains(input.Filter) ||
                    x.Definition.Code.Contains(input.Filter));
            }

            // Count
            var totalCount = query.Count();

            // Sorting
            query = !string.IsNullOrWhiteSpace(input.Sorting)
                ? input.Sorting switch
                {
                    "Name" => query.OrderBy(x => x.Definition.Name),
                    "Name DESC" => query.OrderByDescending(x => x.Definition.Name),
                    "Code" => query.OrderBy(x => x.Definition.Code),
                    "CurrentStock" => query.OrderBy(x => x.Ingredient.CurrentStock),
                    "CurrentStock DESC" => query.OrderByDescending(x => x.Ingredient.CurrentStock),
                    _ => query.OrderBy(x => x.Definition.Name)
                }
                : query.OrderBy(x => x.Definition.Name);

            // Paging
            query = query.Skip(input.SkipCount).Take(input.MaxResultCount);

            var results = query.ToList();

            var dtos = results.Select(x => MapToIngredientDto(x.Ingredient, x.Definition)).ToList();

            return new PagedResultDto<IngredientDto>(totalCount, dtos);
        }

        public async Task<List<IngredientLookupDto>> GetLookupAsync()
        {
            var ingredientQuery = await _ingredientRepository.GetQueryableAsync();
            var definitionQuery = await _definitionRepository.GetQueryableAsync();

            var results =
                (from i in ingredientQuery
                 where i.IsActive
                 join d in definitionQuery on i.IngredientDefinitionId equals d.Id
                 orderby d.Name
                 select new { Ingredient = i, Definition = d })
                .ToList();

            return results.Select(x => new IngredientLookupDto
            {
                Id = x.Ingredient.Id,
                IngredientDefinitionId = x.Definition.Id,
                Name = x.Definition.Name,
                Code = x.Definition.Code,
                BaseUnitCode = x.Definition.BaseUnit.Code,
                UnitCost = x.Ingredient.UnitCost
            }).ToList();
        }

        public async Task<List<IngredientDefinitionLookupDto>> GetDefinitionLookupAsync()
        {
            var query = await _definitionRepository.GetQueryableAsync();

            var definitions = query.OrderBy(d => d.Name).ToList();

            return definitions.Select(d => new IngredientDefinitionLookupDto
            {
                Id = d.Id,
                Name = d.Name,
                Code = d.Code,
                BaseUnitCode = d.BaseUnit.Code
            }).ToList();
        }

        [Authorize(Policy = InventoryPermissions.Ingredients.Create)]
        public async Task<IngredientDto> CreateAsync(CreateIngredientDto input)
        {
            // Code unique kontrolü (tenant geneli tanım)
            if (await _definitionRepository.AnyAsync(d => d.Code == input.Code))
            {
                throw new BusinessException(
                    code: "Inventory:DuplicateIngredientCode",
                    message: $"Ingredient with code '{input.Code}' already exists"
                );
            }

            // Base unit oluştur
            var baseUnit = CreateUnitOfMeasure(input.BaseUnitCode);

            // Tanım oluştur
            var definition = new IngredientDefinition(
                GuidGenerator.Create(),
                input.Name,
                input.Code,
                baseUnit
            );

            definition.SetDescription(input.Description);

            // Unit conversions ekle
            if (input.UnitConversions != null && input.UnitConversions.Any())
            {
                foreach (var conversionDto in input.UnitConversions)
                {
                    var alternativeUnit = CreateUnitOfMeasure(conversionDto.UnitCode);

                    definition.AddUnitConversion(
                        alternativeUnit,
                        conversionDto.ConversionFactor,
                        conversionDto.IsForPurchase,
                        conversionDto.IsForRecipe
                    );
                }
            }

            await _definitionRepository.InsertAsync(definition);

            // Stok kaydı hangi şube(ler)de açılacak?
            // - input.OrganizationUnitIds açıkça verilmişse (ör. merkez operatör birden fazla/tüm
            //   şubeyi seçmiştir) TAM OLARAK o şubelerde açılır.
            // - Verilmemişse, bir şubenin kendi hammaddesini eklemesi senaryosu: SADECE o anki
            //   (current) şubede açılır - başka hiçbir şubeye otomatik yayılmaz.
            List<Guid> targetOrganizationUnitIds;
            if (input.OrganizationUnitIds != null && input.OrganizationUnitIds.Any())
            {
                targetOrganizationUnitIds = input.OrganizationUnitIds.Distinct().ToList();

                var existingCount = await _organizationUnitRepository.CountAsync(
                    ou => targetOrganizationUnitIds.Contains(ou.Id));
                if (existingCount != targetOrganizationUnitIds.Count)
                {
                    throw new BusinessException(
                        code: "Inventory:OrganizationUnitNotFound",
                        message: "One or more selected organization units do not exist"
                    );
                }
            }
            else if (_currentOu.Id.HasValue)
            {
                targetOrganizationUnitIds = new List<Guid> { _currentOu.Id.Value };
            }
            else
            {
                throw new BusinessException("Shared:OrganizationUnit:CurrentNotSelected")
                    .WithData("Header", "X-OrganizationUnitId");
            }

            Ingredient? primaryStock = null;

            foreach (var organizationUnitId in targetOrganizationUnitIds)
            {
                var stock = new Ingredient(
                    GuidGenerator.Create(),
                    definition.Id,
                    input.UnitCost,
                    input.Currency
                );

                stock.OrganizationUnitId = organizationUnitId;
                stock.SetReorderPoint(input.ReorderPoint);
                stock.SetTargetStockLevel(input.TargetStockLevel);
                stock.SetPreferredSupplier(input.PreferredSupplierId);
                stock.SetLeadTime(input.LeadTimeDays);
                stock.SetWasteRate(input.WastePercentage);

                await _ingredientRepository.InsertAsync(stock);

                // Dönüş DTO'su için: mümkünse oluşturanın o anki şubesindeki kaydı tercih et,
                // yoksa ilk oluşturulanı kullan.
                if (primaryStock == null || (_currentOu.Id.HasValue && organizationUnitId == _currentOu.Id.Value))
                {
                    primaryStock = stock;
                }
            }

            if (primaryStock == null)
            {
                // Buraya normalde düşülmez (yukarıda ya explicit liste ya current OU zorunlu
                // kılınıyor) - yine de tanım-only DTO fallback'i korunuyor.
                return BuildIngredientDtoWithoutStock(definition, input);
            }

            return MapToIngredientDto(primaryStock, definition);
        }

        [Authorize(Policy = InventoryPermissions.Ingredients.Update)]
        public async Task<IngredientDto> UpdateAsync(Guid id, UpdateIngredientDto input)
        {
            var ingredient = await _ingredientRepository.GetAsync(id);
            var definition = await _definitionRepository.GetAsync(ingredient.IngredientDefinitionId);

            // Tanım bilgilerini güncelle
            definition.SetName(input.Name);
            definition.SetDescription(input.Description);

            // Unit conversions güncelle (basit yaklaşım: clear + add)
            if (input.UnitConversions != null)
            {
                var existingConversions = definition.UnitConversions.ToList();
                foreach (var existing in existingConversions)
                {
                    definition.RemoveUnitConversion(existing.AlternativeUnit.Code);
                }

                foreach (var conversionDto in input.UnitConversions)
                {
                    var alternativeUnit = CreateUnitOfMeasure(conversionDto.UnitCode);

                    definition.AddUnitConversion(
                        alternativeUnit,
                        conversionDto.ConversionFactor,
                        conversionDto.IsForPurchase,
                        conversionDto.IsForRecipe
                    );
                }
            }

            await _definitionRepository.UpdateAsync(definition);

            // Şubeye özel stok/maliyet bilgilerini güncelle
            ingredient.SetUnitCost(input.UnitCost, input.Currency);
            ingredient.SetReorderPoint(input.ReorderPoint);
            ingredient.SetTargetStockLevel(input.TargetStockLevel);
            ingredient.SetPreferredSupplier(input.PreferredSupplierId);
            ingredient.SetLeadTime(input.LeadTimeDays);
            ingredient.SetWasteRate(input.WastePercentage);

            await _ingredientRepository.UpdateAsync(ingredient);

            return MapToIngredientDto(ingredient, definition);
        }

        [Authorize(Policy = InventoryPermissions.Ingredients.Delete)]
        public async Task DeleteAsync(Guid id)
        {
            // Soft delete (ABP otomatik yapar) - yalnızca bu şubenin stok kaydı silinir,
            // tanım ve diğer şubelerin stok kayıtları etkilenmez.
            await _ingredientRepository.DeleteAsync(id);
        }

        [Authorize(Policy = InventoryPermissions.Ingredients.Activate)]
        public async Task<IngredientDto> ActivateAsync(Guid id)
        {
            var ingredient = await _ingredientRepository.GetAsync(id);
            ingredient.Activate();
            await _ingredientRepository.UpdateAsync(ingredient);

            var definition = await _definitionRepository.GetAsync(ingredient.IngredientDefinitionId);
            return MapToIngredientDto(ingredient, definition);
        }

        [Authorize(Policy = InventoryPermissions.Ingredients.Deactivate)]
        public async Task<IngredientDto> DeactivateAsync(Guid id)
        {
            var ingredient = await _ingredientRepository.GetAsync(id);
            ingredient.Deactivate();
            await _ingredientRepository.UpdateAsync(ingredient);

            var definition = await _definitionRepository.GetAsync(ingredient.IngredientDefinitionId);
            return MapToIngredientDto(ingredient, definition);
        }

        [Authorize(Policy = InventoryPermissions.Ingredients.Update)]
        public async Task<IngredientDto> AddUnitConversionAsync(Guid id, CreateIngredientUnitConversionDto input)
        {
            var ingredient = await _ingredientRepository.GetAsync(id);
            var definition = await _definitionRepository.GetAsync(ingredient.IngredientDefinitionId);

            var alternativeUnit = CreateUnitOfMeasure(input.UnitCode);

            definition.AddUnitConversion(
                alternativeUnit,
                input.ConversionFactor,
                input.IsForPurchase,
                input.IsForRecipe
            );

            await _definitionRepository.UpdateAsync(definition);

            return MapToIngredientDto(ingredient, definition);
        }

        [Authorize(Policy = InventoryPermissions.Ingredients.Update)]
        public async Task<IngredientDto> RemoveUnitConversionAsync(Guid id, string unitCode)
        {
            var ingredient = await _ingredientRepository.GetAsync(id);
            var definition = await _definitionRepository.GetAsync(ingredient.IngredientDefinitionId);

            definition.RemoveUnitConversion(unitCode);

            await _definitionRepository.UpdateAsync(definition);

            return MapToIngredientDto(ingredient, definition);
        }

        /* ========================================
         * PRIVATE HELPERS
         * ======================================== */

        private IngredientDto MapToIngredientDto(Ingredient ingredient, IngredientDefinition definition)
        {
            var dto = ObjectMapper.Map<Ingredient, IngredientDto>(ingredient);

            dto.IngredientDefinitionId = definition.Id;
            dto.Name = definition.Name;
            dto.Code = definition.Code;
            dto.Description = definition.Description;
            dto.BaseUnitCode = definition.BaseUnit.Code;
            dto.BaseUnitName = definition.BaseUnit.Name;
            dto.BaseUnitType = (int)definition.BaseUnit.Type;
            dto.UnitConversions = ObjectMapper.Map<List<IngredientUnitConversion>, List<IngredientUnitConversionDto>>(
                definition.UnitConversions.ToList());

            return dto;
        }

        /// <summary>
        /// Tenant'ın henüz hiç şubesi olmadığı (ör. yeni oluşturulmuş tenant) edge-case'i için:
        /// sadece tanım oluştu, hiçbir şubede stok kaydı yok. Dönüş DTO'su input'taki değerlerle
        /// dolduruluyor, ancak Id/CreationTime gibi alanlar henüz var olmayan bir stok kaydına
        /// ait olamayacağından boş bırakılıyor.
        /// </summary>
        private IngredientDto BuildIngredientDtoWithoutStock(IngredientDefinition definition, CreateIngredientDto input)
        {
            return new IngredientDto
            {
                Id = Guid.Empty,
                IngredientDefinitionId = definition.Id,
                Name = definition.Name,
                Code = definition.Code,
                Description = definition.Description,
                BaseUnitCode = definition.BaseUnit.Code,
                BaseUnitName = definition.BaseUnit.Name,
                BaseUnitType = (int)definition.BaseUnit.Type,
                UnitConversions = ObjectMapper.Map<List<IngredientUnitConversion>, List<IngredientUnitConversionDto>>(
                    definition.UnitConversions.ToList()),
                CurrentStock = 0,
                ReorderPoint = input.ReorderPoint,
                TargetStockLevel = input.TargetStockLevel,
                UnitCost = input.UnitCost,
                Currency = input.Currency,
                WastePercentage = input.WastePercentage,
                TotalValue = 0,
                IsBelowReorderPoint = false,
                PreferredSupplierId = input.PreferredSupplierId,
                LeadTimeDays = input.LeadTimeDays,
                IsActive = true,
                CreationTime = DateTime.UtcNow
            };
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
