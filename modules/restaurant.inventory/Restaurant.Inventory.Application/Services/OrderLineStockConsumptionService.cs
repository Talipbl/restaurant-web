using Microsoft.Extensions.Localization;
using Restaurant.Inventory.Localization;
using Restaurant.Inventory.Entities;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Volo.Abp;
using Volo.Abp.DependencyInjection;
using Volo.Abp.Domain.Repositories;

namespace Restaurant.Inventory.Services
{
    /// <summary>
    /// Sipariş satırlarının stok tüketimini gerçekleştirir. 
    /// Hem mutfağa gönderme hem de mutfağı atlayan doğrudan teslim aynı bu servisi çağırır.
    /// "Hangi olay tetikledi" bilgisi bu servise hiç ulaşmaz. İkisi de satır eklenirken dondurulmuş
    /// planı şubeye özel stok kartlarına çevirir; satışta reçete yeniden çözülmez.
    /// </summary>
    public class OrderLineStockConsumptionService : ITransientDependency
    {
        private readonly InventoryManager _inventoryManager;
        private readonly IStringLocalizer<InventoryResource> _localizer;
        private readonly SaleStockRule _saleStockRule;
        private readonly IRepository<OrderLineConsumptionPlan, Guid> _consumptionPlanRepository;

        public OrderLineStockConsumptionService(
            InventoryManager inventoryManager,
            IStringLocalizer<InventoryResource> localizer,
            SaleStockRule saleStockRule,
            IRepository<OrderLineConsumptionPlan, Guid> consumptionPlanRepository)
        {
            _inventoryManager = inventoryManager;
            _localizer = localizer;
            _saleStockRule = saleStockRule;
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
            if (!await _saleStockRule.IsStockTrackedAsync())
            {
                return;
            }

            var (lineRequirements, combinedRequirements) = await CalculateRequirementsAsync(
                orderId, organizationUnitId, lines);

            if (combinedRequirements.Count == 0)
            {
                return;
            }

            await EnsureStockAvailableAsync(organizationUnitId, combinedRequirements);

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
        /// Her satırın satır eklenirken dondurulmuş planından birim başına malzeme ihtiyacını alır,
        /// satırın gerçek miktarıyla çarpar ve şubeye özel Ingredient stok kaydına çevirir (bkz.
        /// InventoryManager.GetOrCreateIngredientAsync - plan bu materyalizasyonu YAPMAZ, yalnızca
        /// "ne kadar" sorusunu cevaplar). Satır bazlı ve stok kartı anahtarlı (lineRequirements, düşüm
        /// için) VE toplam ve tanım anahtarlı (combinedRequirements, ön kontrol için) olmak üzere iki
        /// görünüm döner. Şubede bir tanımın tek kartı olduğundan iki anahtar aynı kalemi gösterir.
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

            foreach (var line in lines)
            {
                var plan = await _consumptionPlanRepository.FindAsync(
                    x => x.OrderId == orderId && x.OrderLineId == line.OrderLineId,
                    includeDetails: true);

                if (plan == null)
                {
                    // Satır ekleyen yol planı aynı iş biriminde dondurur; plansız satır bir hatanın
                    // sonucudur. Güncel reçeteye sessizce düşmek yanlış stok düşümü olurdu.
                    throw new BusinessException(InventoryErrorCodes.OrderLineConsumptionPlanMissing)
                        .WithData("OrderId", orderId)
                        .WithData("OrderLineId", line.OrderLineId);
                }

                var unitRequirements = plan.Requirements.ToDictionary(
                    x => x.IngredientDefinitionId,
                    x => (x.Quantity, x.UnitCode));

                var perLine = new Dictionary<Guid, (decimal Quantity, string UnitCode)>();

                foreach (var (definitionId, (unitQuantity, unitCode)) in unitRequirements)
                {
                    var ingredient = await _inventoryManager.GetOrCreateIngredientAsync(definitionId, organizationUnitId);
                    var quantity = unitQuantity * line.Quantity;

                    perLine[ingredient.Id] = perLine.TryGetValue(ingredient.Id, out var existing)
                        ? (existing.Quantity + quantity, unitCode)
                        : (quantity, unitCode);
                }

                foreach (var (definitionId, (unitQuantity, unitCode)) in unitRequirements)
                {
                    var quantity = unitQuantity * line.Quantity;

                    combinedRequirements[definitionId] = combinedRequirements.TryGetValue(definitionId, out var existing)
                        ? (existing.Quantity + quantity, unitCode)
                        : (quantity, unitCode);
                }

                lineRequirements[line.OrderLineId] = perLine;
            }

            return (lineRequirements, combinedRequirements);
        }

        private async Task EnsureStockAvailableAsync(
            Guid organizationUnitId,
            Dictionary<Guid, (decimal Quantity, string UnitCode)> combinedRequirements)
        {
            // Satışın stok kuralı tek yerde; geçiş hazırlık sayımı da aynısını kullanır.
            if (!await _saleStockRule.IsEnforcedAsync())
            {
                return;
            }

            var insufficient = await _saleStockRule.GetInsufficientDefinitionsAsync(
                organizationUnitId, combinedRequirements);

            if (insufficient.Count > 0)
            {
                throw new BusinessException(InventoryErrorCodes.BulkInsufficientStock)
                    .WithData("Ingredients", string.Join(", ", insufficient.Select(x => x.Name)));
            }
        }
    }
}
