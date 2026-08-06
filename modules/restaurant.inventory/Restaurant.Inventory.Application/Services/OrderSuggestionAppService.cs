using Microsoft.AspNetCore.Authorization;
using Restaurant.Inventory.Dtos.OrderSuggestionDtos;
using Restaurant.Inventory.Dtos.PurchaseOrderDtos;
using Restaurant.Inventory.Dtos.SupplierIngredientDtos;
using Restaurant.Inventory.Entities;
using Restaurant.Inventory.Permissions;
using Restaurant.Inventory.Repositories;
using Restaurant.Inventory.Settings;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Volo.Abp;
using Volo.Abp.Settings;

namespace Restaurant.Inventory.Services
{
    /// <summary>
    /// Otomatik sipariş önerisi (bkz. REST-145/161/162/163). Kalıcı bir aggregate DEĞİLDİR - her
    /// istekte, o anki stok/tüketim/fiyat verisinden anlık hesaplanır. Tedarikçi seçimi ve fiyat
    /// karşılaştırması ISupplierIngredientAppService.GetPriceComparisonAsync üzerinden yapılır
    /// (aynı normalize-fiyat mantığının tekrarlanmaması için); siparişe dönüştürme ise
    /// IPurchaseOrderAppService.CreateAsync/AddLineAsync'i tedarikçi bazında gruplayarak çağırır.
    /// </summary>
    public class OrderSuggestionAppService : AppService, IOrderSuggestionAppService
    {
        private readonly IIngredientRepository _ingredientRepository;
        private readonly ISupplierIngredientAppService _supplierIngredientAppService;
        private readonly IPurchaseOrderAppService _purchaseOrderAppService;
        private readonly InventoryManager _inventoryManager;

        public OrderSuggestionAppService(
            IIngredientRepository ingredientRepository,
            ISupplierIngredientAppService supplierIngredientAppService,
            IPurchaseOrderAppService purchaseOrderAppService,
            InventoryManager inventoryManager)
        {
            _ingredientRepository = ingredientRepository;
            _supplierIngredientAppService = supplierIngredientAppService;
            _purchaseOrderAppService = purchaseOrderAppService;
            _inventoryManager = inventoryManager;
        }

        [Authorize(Policy = ProcurementPermissions.OrderSuggestions.View)]
        public async Task<List<OrderSuggestionDto>> GetListAsync()
        {
            var candidates = await _ingredientRepository.GetActiveListWithDefinitionAsync();

            if (candidates.Count == 0)
            {
                return new List<OrderSuggestionDto>();
            }

            var lookbackDays = await SettingProvider.GetAsync<int>(InventorySettings.ConsumptionLookbackDays);
            var safetyDays = await SettingProvider.GetAsync<int>(InventorySettings.SafetyStockDays);
            var defaultLeadTimeDays = await SettingProvider.GetAsync<int>(InventorySettings.DefaultLeadTimeDays);

            var ingredientIds = candidates.Select(c => c.Ingredient.Id).ToList();
            var dailyRates = await _inventoryManager.GetDailyConsumptionRatesAsync(ingredientIds, lookbackDays);

            var result = new List<OrderSuggestionDto>();

            foreach (var candidate in candidates)
            {
                var ingredient = candidate.Ingredient;
                var definition = candidate.Definition;

                var usedDefaultLeadTime = !ingredient.LeadTimeDays.HasValue;
                var effectiveLeadTimeDays = ingredient.LeadTimeDays ?? defaultLeadTimeDays;
                var dailyRate = dailyRates.GetValueOrDefault(ingredient.Id, 0m);

                var baseSuggestion = OrderSuggestionCalculator.CalculateBaseSuggestedQuantity(
                    ingredient, dailyRate, effectiveLeadTimeDays, safetyDays);

                if (baseSuggestion <= 0)
                {
                    continue;
                }

                var priceComparison = await _supplierIngredientAppService.GetPriceComparisonAsync(definition.Id);
                var (resolvedPrice, selectionReason) = ResolveSupplierPrice(ingredient, priceComparison);

                var purchaseUnitCode = resolvedPrice?.PurchaseUnitCode ?? definition.BaseUnit.Code;
                var (purchaseQuantity, baseEquivalent) = OrderSuggestionCalculator.RoundToPurchaseUnit(
                    definition, baseSuggestion, purchaseUnitCode, resolvedPrice?.MinimumOrderQuantity);

                result.Add(new OrderSuggestionDto
                {
                    IngredientDefinitionId = definition.Id,
                    IngredientName = definition.Name,
                    IngredientCode = definition.Code,
                    BaseUnitCode = definition.BaseUnit.Code,
                    CurrentStock = ingredient.CurrentStock,
                    ReorderPoint = ingredient.ReorderPoint,
                    TargetStockLevel = ingredient.TargetStockLevel,
                    DailyConsumptionRate = dailyRate,
                    LeadTimeDays = effectiveLeadTimeDays,
                    UsedDefaultLeadTime = usedDefaultLeadTime,
                    SuggestedBaseQuantity = baseSuggestion,
                    PurchaseUnitCode = purchaseUnitCode,
                    SuggestedPurchaseQuantity = purchaseQuantity,
                    BaseUnitEquivalentAfterRounding = baseEquivalent,
                    SupplierId = resolvedPrice?.SupplierId,
                    SupplierTitle = resolvedPrice?.SupplierTitle,
                    UnitPrice = resolvedPrice?.UnitPrice,
                    TaxRate = resolvedPrice?.TaxRate,
                    Currency = resolvedPrice?.Currency,
                    MinimumOrderQuantity = resolvedPrice?.MinimumOrderQuantity,
                    SelectionReason = (int)selectionReason
                });
            }

            return result.OrderBy(r => r.IngredientName).ToList();
        }

        /// <summary>
        /// Not: bu metot ProcurementPermissions.PurchaseOrders.Create ile korunur, ancak içeride
        /// çağrılan AddLineAsync kendi başına .Update iznini de gerektirir (ABP yetkilendirme
        /// interceptor'ı in-process AppService çağrılarında da devrededir) - önerileri siparişe
        /// dönüştürecek kullanıcının her ikisine de sahip olması beklenir.
        /// </summary>
        [Authorize(Policy = ProcurementPermissions.PurchaseOrders.Create)]
        public async Task<List<PurchaseOrderDto>> ConvertToPurchaseOrdersAsync(ConvertOrderSuggestionsToPurchaseOrdersDto input)
        {
            if (input.Lines.Count == 0)
            {
                throw new BusinessException(InventoryErrorCodes.OrderSuggestionConversionMustHaveAtLeastOneLine);
            }

            var results = new List<PurchaseOrderDto>();

            // Sıra numarası üretimi (bkz. PurchaseOrderAppService.GenerateOrderNumberAsync) o günkü
            // sipariş sayısına bakıyor - gruplar arasında SIRAYLA (paralel değil) işlenmeli ki bir
            // önceki grubun eklediği sipariş bir sonrakinin sayımına yansısın.
            foreach (var group in input.Lines.GroupBy(l => l.SupplierId))
            {
                var firstLine = group.First();

                var order = await _purchaseOrderAppService.CreateAsync(new CreatePurchaseOrderDto
                {
                    SupplierId = group.Key,
                    OrderDate = Clock.Now.Date,
                    Currency = firstLine.Currency
                });

                var updated = order;
                foreach (var line in group)
                {
                    updated = await _purchaseOrderAppService.AddLineAsync(order.Id, new AddPurchaseOrderLineDto
                    {
                        IngredientDefinitionId = line.IngredientDefinitionId,
                        Quantity = line.Quantity,
                        PurchaseUnitCode = line.PurchaseUnitCode,
                        UnitPrice = line.UnitPrice,
                        TaxRate = line.TaxRate
                    });
                }

                results.Add(updated);
            }

            return results;
        }

        private static (IngredientSupplierPriceComparisonDto? Price, OrderSuggestionSupplierSelectionReason Reason) ResolveSupplierPrice(
            Ingredient ingredient,
            List<IngredientSupplierPriceComparisonDto> priceComparison)
        {
            if (priceComparison.Count == 0)
            {
                return (null, OrderSuggestionSupplierSelectionReason.NoSupplierPriceFound);
            }

            if (ingredient.PreferredSupplierId.HasValue)
            {
                var preferred = priceComparison.FirstOrDefault(p => p.SupplierId == ingredient.PreferredSupplierId.Value);
                if (preferred != null)
                {
                    return (preferred, OrderSuggestionSupplierSelectionReason.PreferredSupplier);
                }

                // GetPriceComparisonAsync sonucu zaten NormalizedPricePerBaseUnit'e göre artan sıralı.
                return (priceComparison[0], OrderSuggestionSupplierSelectionReason.PreferredSupplierHadNoCurrentPrice);
            }

            return (priceComparison[0], OrderSuggestionSupplierSelectionReason.CheapestPrice);
        }
    }
}
