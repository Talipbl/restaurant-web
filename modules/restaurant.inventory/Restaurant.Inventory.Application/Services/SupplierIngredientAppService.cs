using Microsoft.AspNetCore.Authorization;
using Restaurant.Inventory.Dtos.SupplierIngredientDtos;
using Restaurant.Inventory.Entities;
using Restaurant.Inventory.Permissions;
using Restaurant.Inventory.Repositories;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Volo.Abp;
using Volo.Abp.Application.Dtos;
using Volo.Abp.Domain.Repositories;

namespace Restaurant.Inventory.Services
{
    /// <summary>
    /// Tedarikçi-malzeme fiyat listesi (REST-142). Fiyatlar tenant geneli IngredientDefinition
    /// düzeyinde tutulur; şube stok kaydına (Ingredient) uygulanmadan önce para birimi kontrolü
    /// GetCurrentPriceForIngredientAsync üzerinden yapılır.
    /// </summary>
    public class SupplierIngredientAppService : AppService, ISupplierIngredientAppService
    {
        private readonly ISupplierIngredientRepository _supplierIngredientRepository;
        private readonly ISupplierRepository _supplierRepository;
        private readonly IIngredientDefinitionRepository _definitionRepository;
        private readonly IIngredientRepository _ingredientRepository;

        public SupplierIngredientAppService(
            ISupplierIngredientRepository supplierIngredientRepository,
            ISupplierRepository supplierRepository,
            IIngredientDefinitionRepository definitionRepository,
            IIngredientRepository ingredientRepository)
        {
            _supplierIngredientRepository = supplierIngredientRepository;
            _supplierRepository = supplierRepository;
            _definitionRepository = definitionRepository;
            _ingredientRepository = ingredientRepository;
        }

        [Authorize(Policy = InventoryPermissions.SupplierIngredients.View)]
        public async Task<SupplierIngredientDto> GetAsync(Guid id)
        {
            var price = await _supplierIngredientRepository.GetAsync(id);
            var supplier = await _supplierRepository.GetAsync(price.SupplierId);
            var definition = await _definitionRepository.GetAsync(price.IngredientDefinitionId);

            return MapToDto(price, supplier, definition);
        }

        [Authorize(Policy = InventoryPermissions.SupplierIngredients.View)]
        public async Task<PagedResultDto<SupplierIngredientDto>> GetListAsync(GetSupplierIngredientListDto input)
        {
            var totalCount = await _supplierIngredientRepository.GetCountAsync(
                supplierId: input.SupplierId,
                ingredientDefinitionId: input.IngredientDefinitionId,
                isActive: input.IsActive);

            var prices = await _supplierIngredientRepository.GetListAsync(
                supplierId: input.SupplierId,
                ingredientDefinitionId: input.IngredientDefinitionId,
                isActive: input.IsActive,
                sorting: input.Sorting,
                skipCount: input.SkipCount,
                maxResultCount: input.MaxResultCount);

            if (prices.Count == 0)
            {
                return new PagedResultDto<SupplierIngredientDto>(totalCount, new List<SupplierIngredientDto>());
            }

            var (suppliers, definitions) = await LoadJoinDataAsync(prices);

            var dtos = prices
                .Select(p => MapToDto(p, suppliers[p.SupplierId], definitions[p.IngredientDefinitionId]))
                .ToList();

            return new PagedResultDto<SupplierIngredientDto>(totalCount, dtos);
        }

        [Authorize(Policy = InventoryPermissions.SupplierIngredients.View)]
        public async Task<List<IngredientSupplierPriceComparisonDto>> GetPriceComparisonAsync(Guid ingredientDefinitionId, DateTime? asOfDate = null)
        {
            var date = (asOfDate ?? Clock.Now).Date;
            var definition = await _definitionRepository.GetAsync(ingredientDefinitionId);

            var currentPrices = await _supplierIngredientRepository.GetCurrentListForDefinitionAsync(ingredientDefinitionId, date);

            if (currentPrices.Count == 0)
            {
                return new List<IngredientSupplierPriceComparisonDto>();
            }

            EnsureAtMostOneCurrentPricePerSupplier(currentPrices, ingredientDefinitionId);

            var supplierIds = currentPrices.Select(p => p.SupplierId).Distinct().ToList();
            var suppliers = (await _supplierRepository.GetListAsync(s => supplierIds.Contains(s.Id)))
                .ToDictionary(s => s.Id);

            return currentPrices
                .Select(p => new IngredientSupplierPriceComparisonDto
                {
                    SupplierIngredientId = p.Id,
                    SupplierId = p.SupplierId,
                    SupplierTitle = suppliers[p.SupplierId].Title,
                    UnitPrice = p.UnitPrice,
                    TaxRate = p.TaxRate,
                    Currency = p.Currency,
                    PurchaseUnitCode = p.PurchaseUnitCode,
                    BaseUnitCode = definition.BaseUnit.Code,
                    NormalizedPricePerBaseUnit = CalculateNormalizedPricePerBaseUnit(definition, p),
                    MinimumOrderQuantity = p.MinimumOrderQuantity,
                    LeadTimeDays = p.LeadTimeDays,
                    ValidFrom = p.ValidFrom,
                    ValidTo = p.ValidTo
                })
                .OrderBy(r => r.NormalizedPricePerBaseUnit)
                .ToList();
        }

        [Authorize(Policy = InventoryPermissions.SupplierIngredients.Create)]
        public async Task<SupplierIngredientDto> CreateAsync(CreateSupplierIngredientDto input)
        {
            var supplier = await _supplierRepository.GetAsync(input.SupplierId);
            var definition = await _definitionRepository.GetAsync(input.IngredientDefinitionId);

            ValidatePurchaseUnit(definition, input.PurchaseUnitCode);

            var price = new SupplierIngredient(
                GuidGenerator.Create(),
                input.SupplierId,
                input.IngredientDefinitionId,
                input.UnitPrice,
                input.TaxRate,
                input.Currency,
                input.PurchaseUnitCode,
                input.ValidFrom,
                input.ValidTo
            );

            price.SetMinimumOrderQuantity(input.MinimumOrderQuantity);
            price.SetLeadTime(input.LeadTimeDays);

            await CloseOpenEndedPriceIfNeededAsync(price);
            await EnsureNoOverlapAsync(price);

            await _supplierIngredientRepository.InsertAsync(price);

            return MapToDto(price, supplier, definition);
        }

        [Authorize(Policy = InventoryPermissions.SupplierIngredients.Update)]
        public async Task<SupplierIngredientDto> UpdateAsync(Guid id, UpdateSupplierIngredientDto input)
        {
            var price = await _supplierIngredientRepository.GetAsync(id);
            var supplier = await _supplierRepository.GetAsync(price.SupplierId);
            var definition = await _definitionRepository.GetAsync(price.IngredientDefinitionId);

            ValidatePurchaseUnit(definition, input.PurchaseUnitCode);

            price.SetUnitPrice(input.UnitPrice);
            price.SetTaxRate(input.TaxRate);
            price.SetCurrency(input.Currency);
            price.SetPurchaseUnitCode(input.PurchaseUnitCode);
            price.SetValidityPeriod(input.ValidFrom, input.ValidTo);
            price.SetMinimumOrderQuantity(input.MinimumOrderQuantity);
            price.SetLeadTime(input.LeadTimeDays);

            if (input.IsActive)
            {
                price.Activate();
            }
            else
            {
                price.Deactivate();
            }

            await EnsureNoOverlapAsync(price);

            await _supplierIngredientRepository.UpdateAsync(price);

            return MapToDto(price, supplier, definition);
        }

        [Authorize(Policy = InventoryPermissions.SupplierIngredients.Delete)]
        public async Task DeleteAsync(Guid id)
        {
            await _supplierIngredientRepository.DeleteAsync(id);
        }

        [Authorize(Policy = InventoryPermissions.SupplierIngredients.View)]
        public async Task<SupplierIngredientDto?> GetCurrentPriceForIngredientAsync(Guid ingredientId, DateTime? asOfDate = null)
        {
            var ingredient = await _ingredientRepository.GetAsync(ingredientId);

            if (!ingredient.PreferredSupplierId.HasValue)
            {
                return null;
            }

            var date = (asOfDate ?? Clock.Now).Date;

            var currentPrices = await _supplierIngredientRepository.GetCurrentAsync(
                ingredient.PreferredSupplierId.Value,
                ingredient.IngredientDefinitionId,
                date);

            if (currentPrices.Count == 0)
            {
                return null;
            }

            if (currentPrices.Count > 1)
            {
                throw new BusinessException(InventoryErrorCodes.MultipleCurrentSupplierIngredientPricesFound)
                    .WithData("SupplierId", ingredient.PreferredSupplierId.Value)
                    .WithData("IngredientDefinitionId", ingredient.IngredientDefinitionId);
            }

            var price = currentPrices[0];

            if (!string.Equals(price.Currency, ingredient.Currency, StringComparison.OrdinalIgnoreCase))
            {
                throw new BusinessException(InventoryErrorCodes.SupplierIngredientCurrencyMismatch)
                    .WithData("PriceCurrency", price.Currency)
                    .WithData("IngredientCurrency", ingredient.Currency);
            }

            var supplier = await _supplierRepository.GetAsync(price.SupplierId);
            var definition = await _definitionRepository.GetAsync(price.IngredientDefinitionId);

            return MapToDto(price, supplier, definition);
        }

        [Authorize(Policy = InventoryPermissions.SupplierIngredients.View)]
        public async Task<SupplierIngredientDto?> GetCurrentPriceAsync(Guid supplierId, Guid ingredientDefinitionId, DateTime? asOfDate = null)
        {
            var date = (asOfDate ?? Clock.Now).Date;

            var currentPrices = await _supplierIngredientRepository.GetCurrentAsync(supplierId, ingredientDefinitionId, date);

            if (currentPrices.Count == 0)
            {
                return null;
            }

            if (currentPrices.Count > 1)
            {
                throw new BusinessException(InventoryErrorCodes.MultipleCurrentSupplierIngredientPricesFound)
                    .WithData("SupplierId", supplierId)
                    .WithData("IngredientDefinitionId", ingredientDefinitionId);
            }

            var price = currentPrices[0];
            var supplier = await _supplierRepository.GetAsync(price.SupplierId);
            var definition = await _definitionRepository.GetAsync(price.IngredientDefinitionId);

            return MapToDto(price, supplier, definition);
        }

        /* ========================================
         * PRIVATE HELPERS
         * ======================================== */

        private void ValidatePurchaseUnit(IngredientDefinition definition, string purchaseUnitCode)
        {
            var validCodes = definition.GetPurchaseUnits().Select(u => u.Code);

            if (!validCodes.Contains(purchaseUnitCode))
            {
                throw new BusinessException(InventoryErrorCodes.InvalidPurchaseUnitForIngredient)
                    .WithData("PurchaseUnitCode", purchaseUnitCode);
            }
        }

        /// <summary>
        /// Aynı tedarikçi+malzeme için açık uçlu bir fiyat varsa ve yeni fiyat ondan sonra
        /// başlıyorsa, öncekini otomatik kapatır (bkz. REST-150). Overlap kontrolünün doğru
        /// çalışabilmesi için değişiklik hemen kaydedilir.
        /// </summary>
        private async Task CloseOpenEndedPriceIfNeededAsync(SupplierIngredient newPrice)
        {
            var openEnded = await _supplierIngredientRepository.GetOpenEndedAsync(
                newPrice.SupplierId,
                newPrice.IngredientDefinitionId);

            if (openEnded != null && newPrice.ValidFrom > openEnded.ValidFrom)
            {
                openEnded.Close(newPrice.ValidFrom.AddDays(-1));
                await _supplierIngredientRepository.UpdateAsync(openEnded, autoSave: true);
            }
        }

        private async Task EnsureNoOverlapAsync(SupplierIngredient price)
        {
            var overlapping = await _supplierIngredientRepository.GetOverlappingAsync(
                price.SupplierId,
                price.IngredientDefinitionId,
                price.ValidFrom,
                price.ValidTo,
                excludeId: price.Id);

            if (overlapping.Count > 0)
            {
                throw new BusinessException(InventoryErrorCodes.OverlappingSupplierIngredientPriceRange)
                    .WithData("SupplierId", price.SupplierId)
                    .WithData("IngredientDefinitionId", price.IngredientDefinitionId);
            }
        }

        private void EnsureAtMostOneCurrentPricePerSupplier(List<SupplierIngredient> currentPrices, Guid ingredientDefinitionId)
        {
            var duplicateSupplierId = currentPrices
                .GroupBy(p => p.SupplierId)
                .Where(g => g.Count() > 1)
                .Select(g => (Guid?)g.Key)
                .FirstOrDefault();

            if (duplicateSupplierId.HasValue)
            {
                throw new BusinessException(InventoryErrorCodes.MultipleCurrentSupplierIngredientPricesFound)
                    .WithData("SupplierId", duplicateSupplierId.Value)
                    .WithData("IngredientDefinitionId", ingredientDefinitionId);
            }
        }

        /// <summary>
        /// UnitPrice / (1 PurchaseUnitCode'un BaseUnit cinsinden karşılığı). Örn: 25 kg'lık çuval
        /// 400 TL ise ve base unit kg ise, normalize fiyat 400 / 25 = 16 TL/kg olur.
        /// </summary>
        private decimal CalculateNormalizedPricePerBaseUnit(IngredientDefinition definition, SupplierIngredient price)
        {
            var baseQuantityPerPurchaseUnit = definition.ConvertToBaseUnit(1, price.PurchaseUnitCode);

            return baseQuantityPerPurchaseUnit == 0
                ? 0
                : price.UnitPrice / baseQuantityPerPurchaseUnit;
        }

        private async Task<(Dictionary<Guid, Supplier> Suppliers, Dictionary<Guid, IngredientDefinition> Definitions)> LoadJoinDataAsync(
            List<SupplierIngredient> prices)
        {
            var supplierIds = prices.Select(p => p.SupplierId).Distinct().ToList();
            var definitionIds = prices.Select(p => p.IngredientDefinitionId).Distinct().ToList();

            var suppliers = (await _supplierRepository.GetListAsync(s => supplierIds.Contains(s.Id)))
                .ToDictionary(s => s.Id);
            var definitions = (await _definitionRepository.GetListAsync(d => definitionIds.Contains(d.Id)))
                .ToDictionary(d => d.Id);

            return (suppliers, definitions);
        }

        private SupplierIngredientDto MapToDto(SupplierIngredient price, Supplier supplier, IngredientDefinition definition)
        {
            var dto = ObjectMapper.Map<SupplierIngredient, SupplierIngredientDto>(price);

            dto.SupplierTitle = supplier.Title;
            dto.IngredientName = definition.Name;
            dto.IngredientCode = definition.Code;
            dto.BaseUnitCode = definition.BaseUnit.Code;

            return dto;
        }
    }
}
