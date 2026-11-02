using Restaurant.Inventory.Entities;
using Restaurant.Inventory.Features;
using Restaurant.Inventory.Repositories;
using Restaurant.Shared.Organizations;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Volo.Abp;
using Volo.Abp.Data;
using Volo.Abp.DependencyInjection;
using Volo.Abp.Domain.Repositories;
using Volo.Abp.Features;
using Volo.Abp.MultiTenancy;

namespace Restaurant.Inventory.Services
{
    /// <summary>
    /// Satışın stok kuralının tek yeri: stok takibi açık mı, eksi stok kapalı mı ve bir şubenin
    /// stoğu verilen tüketimi karşılıyor mu. Satış yolu (<see cref="OrderLineStockConsumptionService"/>)
    /// ve geçiş hazırlık sayımı bu sınıfı çağırır; ikisi ayrı kural yazarsa hazırlık kartı kutunun
    /// fiilen reddetmeyeceği ürünü sayar ya da reddedeceğini atlar.
    ///
    /// <para>
    /// Salt okunurdur, stok kartı açmaz: kartı olmayan tanımın bakiyesi 0 sayılır. Satış yolu kartı
    /// önce kendisi açar (<see cref="InventoryManager.GetOrCreateIngredientAsync(Guid, Guid)"/>) ve
    /// yeni kartın bakiyesi de 0'dır; sonuç aynıdır.
    /// </para>
    /// </summary>
    public class SaleStockRule : ITransientDependency
    {
        private readonly IFeatureChecker _featureChecker;
        private readonly InventoryManager _inventoryManager;
        private readonly IIngredientRepository _ingredientRepository;
        private readonly IRepository<IngredientDefinition, Guid> _definitionRepository;
        private readonly ProductConsumptionResolver _consumptionResolver;
        private readonly IDataFilter _dataFilter;
        private readonly ICurrentTenant _currentTenant;

        public SaleStockRule(
            IFeatureChecker featureChecker,
            InventoryManager inventoryManager,
            IIngredientRepository ingredientRepository,
            IRepository<IngredientDefinition, Guid> definitionRepository,
            ProductConsumptionResolver consumptionResolver,
            IDataFilter dataFilter,
            ICurrentTenant currentTenant)
        {
            _featureChecker = featureChecker;
            _inventoryManager = inventoryManager;
            _ingredientRepository = ingredientRepository;
            _definitionRepository = definitionRepository;
            _consumptionResolver = consumptionResolver;
            _dataFilter = dataFilter;
            _currentTenant = currentTenant;
        }

        /// <summary>Stok takibi açık mı. Kapalıyken satış stoğa hiç dokunmaz.</summary>
        public virtual Task<bool> IsStockTrackedAsync()
        {
            return _featureChecker.IsEnabledAsync(InventoryFeatures.GroupName);
        }

        /// <summary>Satış yetersiz stokta reddedilir mi: stok takibi açık ve eksi stok kapalı.</summary>
        public virtual async Task<bool> IsEnforcedAsync()
        {
            return await IsStockTrackedAsync() && !await _inventoryManager.IsNegativeStockAllowedAsync();
        }

        /// <summary>
        /// Şubenin stoğunun karşılamadığı tanımlar. Gereksinim tanım kimliğiyle verilir (miktar ve
        /// birim); karşılaştırma <see cref="InventoryManager.EvaluateAvailability"/> ile yapılır.
        /// </summary>
        public virtual async Task<List<IngredientDefinition>> GetInsufficientDefinitionsAsync(
            Guid organizationUnitId,
            IReadOnlyDictionary<Guid, (decimal Quantity, string UnitCode)> requirements)
        {
            if (requirements.Count == 0)
            {
                return new List<IngredientDefinition>();
            }

            var stock = await LoadStockAsync(organizationUnitId, requirements.Keys);

            return requirements
                .Where(requirement => !IsCovered(stock, requirement.Key, requirement.Value))
                .Select(requirement => stock.Definitions[requirement.Key])
                .ToList();
        }

        /// <summary>
        /// Verilen satışa açık varyantlardan kaçının 1 adetlik, modifiyesiz satışı "yetersiz stok"
        /// diye reddedilir. Stok tüketmeyen varyant sayılmaz. Tüketimi çözülemeyen varyant
        /// (ör. stok bağlantısı eksik) de sayılmaz: o satış yetersiz stokla değil başka bir iş
        /// hatasıyla düşer.
        /// </summary>
        public virtual async Task<int> CountProductsBlockedForSingleUnitAsync(
            Guid organizationUnitId,
            IReadOnlyCollection<Guid> productVariantIds)
        {
            var plans = new List<Dictionary<Guid, (decimal Quantity, string UnitCode)>>();

            foreach (var productVariantId in productVariantIds)
            {
                try
                {
                    var plan = await _consumptionResolver.ResolvePlanAsync(new ProductConsumptionRequest
                    {
                        ProductVariantId = productVariantId,
                        OrganizationUnitId = organizationUnitId
                    });

                    if (plan.Requirements.Count > 0)
                    {
                        plans.Add(plan.Requirements);
                    }
                }
                catch (BusinessException)
                {
                    // Satış bu varyantı yetersiz stok dışında bir sebeple reddeder.
                }
            }

            if (plans.Count == 0)
            {
                return 0;
            }

            var stock = await LoadStockAsync(
                organizationUnitId, plans.SelectMany(plan => plan.Keys).Distinct().ToList());

            var blocked = 0;

            foreach (var plan in plans)
            {
                try
                {
                    if (plan.Any(requirement => !IsCovered(stock, requirement.Key, requirement.Value)))
                    {
                        blocked++;
                    }
                }
                catch (BusinessException)
                {
                    // Birim dönüşümü yapılamıyorsa satış da aynı hatayla düşer; yetersiz stok değildir.
                }
            }

            return blocked;
        }

        private static bool IsCovered(
            StockSnapshot stock,
            Guid definitionId,
            (decimal Quantity, string UnitCode) requirement)
        {
            if (!stock.Definitions.TryGetValue(definitionId, out var definition))
            {
                throw new BusinessException(InventoryErrorCodes.IngredientDefinitionNotFound)
                    .WithData("IngredientDefinitionId", definitionId);
            }

            stock.Cards.TryGetValue(definitionId, out var card);

            return InventoryManager
                .EvaluateAvailability(card, definition, requirement.Quantity, requirement.UnitCode)
                .IsAvailable;
        }

        /// <summary>
        /// Tanımlar ve şubenin kartları, satış yolunun bulacağı kartla aynı: önce silinmemiş kart;
        /// yoksa satış yolunun canlandıracağı silinmiş kart (türetilmiş kimlikli, bakiyesi korunur).
        /// Sorgu şubeyi açıkça verdiği için şube filtresi kapatılır.
        /// </summary>
        private async Task<StockSnapshot> LoadStockAsync(Guid organizationUnitId, IEnumerable<Guid> definitionIds)
        {
            var ids = definitionIds.ToList();

            var definitions = await _definitionRepository.GetListAsync(d => ids.Contains(d.Id));

            List<Ingredient> cards;
            using (_dataFilter.Disable<ISoftDelete>())
            using (_dataFilter.Disable<IMultiOrganizationUnit>())
            {
                cards = await _ingredientRepository.GetListAsync(i =>
                    ids.Contains(i.IngredientDefinitionId) && i.OrganizationUnitId == organizationUnitId);
            }

            var cardByDefinition = new Dictionary<Guid, Ingredient>();

            foreach (var group in cards.GroupBy(card => card.IngredientDefinitionId))
            {
                var derivedId = IngredientStockCardId.Create(_currentTenant.Id, group.Key, organizationUnitId);
                var card = group.FirstOrDefault(x => !x.IsDeleted)
                    ?? group.FirstOrDefault(x => x.Id == derivedId);

                if (card != null)
                {
                    cardByDefinition[group.Key] = card;
                }
            }

            return new StockSnapshot(definitions.ToDictionary(d => d.Id), cardByDefinition);
        }

        private sealed record StockSnapshot(
            Dictionary<Guid, IngredientDefinition> Definitions,
            Dictionary<Guid, Ingredient> Cards);
    }
}
