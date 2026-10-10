using Microsoft.Extensions.Localization;
using Restaurant.Inventory.Features;
using Restaurant.Inventory.Localization;
using Restaurant.Inventory.Repositories;
using Restaurant.Inventory.Entities;
using Restaurant.Inventory.Settings;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Volo.Abp;
using Volo.Abp.DependencyInjection;
using Volo.Abp.Features;
using Volo.Abp.Domain.Repositories;
using Volo.Abp.Settings;

namespace Restaurant.Inventory.Services
{
    /// <summary>
    /// Sipariş satırlarının stok tüketimini gerçekleştirir. 
    /// Hem mutfağa gönderme hem de mutfağı atlayan doğrudan teslim aynı bu servisi çağırır.
    /// "Hangi olay tetikledi" bilgisi bu servise hiç ulaşmaz. İkisi de rollout ayarına göre
    /// dondurulmuş planı veya canlı resolver'ı şubeye özel stok kartlarına çevirir.
    /// </summary>
    public class OrderLineStockConsumptionService : ITransientDependency
    {
        private readonly IIngredientRepository _ingredientRepository;
        private readonly ProductConsumptionResolver _productConsumptionResolver;
        private readonly InventoryManager _inventoryManager;
        private readonly ISettingProvider _settingProvider;
        private readonly IStringLocalizer<InventoryResource> _localizer;
        private readonly IFeatureChecker _featureChecker;
        private readonly IRepository<OrderLineConsumptionPlan, Guid> _consumptionPlanRepository;

        public OrderLineStockConsumptionService(
            IIngredientRepository ingredientRepository,
            ProductConsumptionResolver productConsumptionResolver,
            InventoryManager inventoryManager,
            ISettingProvider settingProvider,
            IStringLocalizer<InventoryResource> localizer,
            IFeatureChecker featureChecker,
            IRepository<OrderLineConsumptionPlan, Guid> consumptionPlanRepository)
        {
            _ingredientRepository = ingredientRepository;
            _productConsumptionResolver = productConsumptionResolver;
            _inventoryManager = inventoryManager;
            _settingProvider = settingProvider;
            _localizer = localizer;
            _featureChecker = featureChecker;
            _consumptionPlanRepository = consumptionPlanRepository;
        }

        /// <summary>Inventory kapalıyken stok takibi sessizce atlanır.
        /// Order akışı bu durumdan bağımsız tamamlanmalıdır.</summary>
        public async Task ConsumeAsync(
            Guid orderId,
            Guid organizationUnitId,
            string orderNumber,
            IReadOnlyList<(int OrderLineId, Guid OrderLineKey, Guid ProductVariantId, decimal Quantity, List<Guid> SelectedModifierOptionIds)> lines)
        {
            if (!await _featureChecker.IsEnabledAsync(InventoryFeatures.GroupName))
            {
                return;
            }

            var (lineRequirements, combinedRequirements) = await CalculateRequirementsAsync(
                orderId, organizationUnitId, lines);

            if (combinedRequirements.Count == 0)
            {
                return;
            }

            await EnsureStockAvailableAsync(combinedRequirements);

            var lineKeys = lines.ToDictionary(x => x.OrderLineId, x => x.OrderLineKey);
            foreach (var (orderLineId, requirements) in lineRequirements)
            {
                foreach (var (ingredientId, (quantity, unitCode)) in requirements)
                {
                    await _inventoryManager.ConsumeStockAsync(
                        ingredientId,
                        quantity,
                        unitCode,
                        StockTransactionType.Sale,
                        referenceNumber: orderNumber,
                        notes: _localizer["Note:Sale", orderNumber].Value,
                        orderLineId: orderLineId,
                        orderLineKey: lineKeys[orderLineId]);
                }
            }
        }

        /// <summary>
        /// Satırlardaki her ürün için ProductConsumptionResolver'ı çağırıp birim
        /// başına malzeme ihtiyacını alır, satırın gerçek miktarıyla çarpar ve şubeye özel
        /// Ingredient stok kaydına çevirir (bkz. InventoryManager.GetOrCreateIngredientAsync -
        /// resolver bu materyalizasyonu YAPMAZ, yalnızca "ne kadar" sorusunu cevaplar). Satır bazlı
        /// (lineRequirements) VE toplam (combinedRequirements, ön kontrol için) olmak üzere iki
        /// görünüm döner.
        /// </summary>
        private async Task<(
            Dictionary<int, Dictionary<Guid, (decimal Quantity, string UnitCode)>> LineRequirements,
            Dictionary<Guid, (decimal Quantity, string UnitCode)> CombinedRequirements)>
            CalculateRequirementsAsync(
                Guid orderId,
                Guid organizationUnitId,
                IReadOnlyList<(int OrderLineId, Guid OrderLineKey, Guid ProductVariantId, decimal Quantity, List<Guid> SelectedModifierOptionIds)> lines)
        {
            var lineRequirements = new Dictionary<int, Dictionary<Guid, (decimal Quantity, string UnitCode)>>();
            var combinedRequirements = new Dictionary<Guid, (decimal Quantity, string UnitCode)>();
            var useFrozenPlans = await _settingProvider.GetAsync<bool>(InventorySettings.UseFrozenConsumptionPlans);

            foreach (var line in lines)
            {
                Dictionary<Guid, (decimal Quantity, string UnitCode)> unitRequirements;

                if (useFrozenPlans)
                {
                    var plan = await _consumptionPlanRepository.FindAsync(
                        x => x.OrderId == orderId && x.OrderLineId == line.OrderLineId,
                        includeDetails: true);

                    if (plan == null)
                    {
                        // Yanlış reçeteyle stok düşmek sessiz veri bozulmasıdır. Rollout öncesi
                        // plan üretimi açılır ve plansız açık satırların boşalması beklenir.
                        throw new BusinessException(InventoryErrorCodes.OrderLineConsumptionPlanMissing)
                            .WithData("OrderId", orderId)
                            .WithData("OrderLineId", line.OrderLineId);
                    }

                    unitRequirements = plan.Requirements.ToDictionary(
                        x => x.IngredientDefinitionId,
                        x => (x.Quantity, x.UnitCode));
                }
                else
                {
                    unitRequirements = await _productConsumptionResolver.ResolveAsync(new ProductConsumptionRequest
                    {
                        ProductVariantId = line.ProductVariantId,
                        OrganizationUnitId = organizationUnitId,
                        SelectedModifierOptionIds = line.SelectedModifierOptionIds
                    });
                }

                var perLine = new Dictionary<Guid, (decimal Quantity, string UnitCode)>();

                foreach (var (definitionId, (unitQuantity, unitCode)) in unitRequirements)
                {
                    var ingredient = await _inventoryManager.GetOrCreateIngredientAsync(definitionId, organizationUnitId);
                    var quantity = unitQuantity * line.Quantity;

                    perLine[ingredient.Id] = perLine.TryGetValue(ingredient.Id, out var existing)
                        ? (existing.Quantity + quantity, unitCode)
                        : (quantity, unitCode);
                }

                foreach (var (ingredientId, (quantity, unitCode)) in perLine)
                {
                    combinedRequirements[ingredientId] = combinedRequirements.TryGetValue(ingredientId, out var existing)
                        ? (existing.Quantity + quantity, unitCode)
                        : (quantity, unitCode);
                }

                lineRequirements[line.OrderLineId] = perLine;
            }

            return (lineRequirements, combinedRequirements);
        }

        private async Task EnsureStockAvailableAsync(Dictionary<Guid, (decimal Quantity, string UnitCode)> combinedRequirements)
        {
            // Eksi stok kararı tek yerde; replay'de kutunun kararı geri çevrilmez.
            if (await _inventoryManager.IsNegativeStockAllowedAsync())
            {
                return;
            }

            var availability = await _inventoryManager.CheckStockAvailabilityAsync(combinedRequirements);

            var insufficientItems = availability
                .Where(x => !x.Value.IsAvailable)
                .Select(x => x.Key)
                .ToList();

            if (insufficientItems.Count > 0)
            {
                var ingredientNames = await _ingredientRepository.GetDefinitionNamesAsync(insufficientItems);

                throw new BusinessException(InventoryErrorCodes.BulkInsufficientStock)
                    .WithData("Ingredients", string.Join(", ", ingredientNames));
            }
        }
    }
}
