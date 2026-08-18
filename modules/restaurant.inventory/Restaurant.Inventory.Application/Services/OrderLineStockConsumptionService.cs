using Microsoft.Extensions.Localization;
using Restaurant.Inventory.Localization;
using Restaurant.Inventory.Repositories;
using Restaurant.Inventory.Settings;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Volo.Abp;
using Volo.Abp.DependencyInjection;
using Volo.Abp.Settings;

namespace Restaurant.Inventory.Services
{
    /// <summary>
    /// Sipariş satırlarının stok tüketimini gerçekleştirir - hem mutfağa gönderme (bkz.
    /// OrderLineFiredEventHandler) hem de mutfağı atlayan doğrudan teslim (bkz.
    /// OrderLineDeliveredEventHandler, REST-200/201: "kolayı mutfağa gönderemem") aynı bu servisi
    /// çağırır. "Hangi olay tetikledi" bilgisi bu servise hiç ulaşmaz - ikisi de aynı şekilde
    /// ProductConsumptionResolver'a (REST-201) sorup şubeye özel stok kartlarına çevirir ve
    /// StockTransactionType.Sale olarak düşer.
    /// Stok düşümü İKİ AŞAMALIDIR: (1) tüm satırların TOPLAM ihtiyacı TEK seferde kontrol edilir
    /// (atomiklik/verimlilik), (2) asıl düşüm SATIR BAZINDA yapılır - her StockTransaction kendi
    /// OrderLineId'sini taşır ki ileride bu satır tek başına Zayi'ye çevrildiğinde (REST-137)
    /// yalnızca o satırın tükettiği miktar geri alınabilsin.
    /// </summary>
    public class OrderLineStockConsumptionService : ITransientDependency
    {
        private readonly IIngredientRepository _ingredientRepository;
        private readonly ProductConsumptionResolver _productConsumptionResolver;
        private readonly InventoryManager _inventoryManager;
        private readonly ISettingProvider _settingProvider;
        private readonly IStringLocalizer<InventoryResource> _localizer;

        public OrderLineStockConsumptionService(
            IIngredientRepository ingredientRepository,
            ProductConsumptionResolver productConsumptionResolver,
            InventoryManager inventoryManager,
            ISettingProvider settingProvider,
            IStringLocalizer<InventoryResource> localizer)
        {
            _ingredientRepository = ingredientRepository;
            _productConsumptionResolver = productConsumptionResolver;
            _inventoryManager = inventoryManager;
            _settingProvider = settingProvider;
            _localizer = localizer;
        }

        public async Task ConsumeAsync(
            Guid organizationUnitId,
            string orderNumber,
            IReadOnlyList<(int OrderLineId, Guid ProductVariantId, decimal Quantity, List<Guid> SelectedModifierOptionIds)> lines)
        {
            var (lineRequirements, combinedRequirements) = await CalculateRequirementsAsync(organizationUnitId, lines);

            if (combinedRequirements.Count == 0)
            {
                return;
            }

            await EnsureStockAvailableAsync(combinedRequirements);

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
                        orderLineId: orderLineId);
                }
            }
        }

        /// <summary>
        /// Satırlardaki her ürün için ProductConsumptionResolver'ı (bkz. REST-201) çağırıp birim
        /// başına malzeme ihtiyacını alır, satırın gerçek miktarıyla çarpar ve şubeye özel
        /// Ingredient stok kaydına çevirir (bkz. InventoryManager.GetOrCreateIngredientAsync -
        /// resolver bu materyalizasyonu YAPMAZ, yalnızca "ne kadar" sorusunu cevaplar). Satır bazlı
        /// (lineRequirements) VE toplam (combinedRequirements, ön kontrol için) olmak üzere iki
        /// görünüm döner.
        /// </summary>
        private async Task<(
            Dictionary<int, Dictionary<Guid, (decimal Quantity, string UnitCode)>> LineRequirements,
            Dictionary<Guid, (decimal Quantity, string UnitCode)> CombinedRequirements)>
            CalculateRequirementsAsync(Guid organizationUnitId, IReadOnlyList<(int OrderLineId, Guid ProductVariantId, decimal Quantity, List<Guid> SelectedModifierOptionIds)> lines)
        {
            var lineRequirements = new Dictionary<int, Dictionary<Guid, (decimal Quantity, string UnitCode)>>();
            var combinedRequirements = new Dictionary<Guid, (decimal Quantity, string UnitCode)>();

            foreach (var line in lines)
            {
                var unitRequirements = await _productConsumptionResolver.ResolveAsync(new ProductConsumptionRequest
                {
                    ProductVariantId = line.ProductVariantId,
                    OrganizationUnitId = organizationUnitId,
                    SelectedModifierOptionIds = line.SelectedModifierOptionIds
                });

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
            if (await _settingProvider.GetAsync<bool>(InventorySettings.AllowNegativeStock))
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
