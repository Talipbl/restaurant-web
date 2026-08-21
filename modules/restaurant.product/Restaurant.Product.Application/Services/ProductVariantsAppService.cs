using Microsoft.AspNetCore.Authorization;
using Restaurant.Inventory.Entities;
using Restaurant.Products.Dtos;
using Restaurant.Products.Entities;
using Restaurant.Products.Enums;
using Restaurant.Products.Permissions;
using Restaurant.Products.Repositories;
using Restaurant.Shared.Data;
using Restaurant.Shared.Enums;
using Restaurant.Shared.Organizations;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Volo.Abp;
using Volo.Abp.Data;
using Volo.Abp.Domain.Repositories;
using Volo.Abp.Identity;

namespace Restaurant.Products.Services
{
    /// <summary>
    /// bkz. REST-182 - var olan bir ürüne EK varyant eklemek ve varyantları doğrudan variantId
    /// üzerinden (varsayılan varyanta çözümleme OLMADAN) yönetmek için. ProductsAppService/
    /// ProductAvailabilityAppService'in productId-sözleşmesi (varsayılan varyanta çözümleme) DEĞİŞMİYOR.
    /// </summary>
    public class ProductVariantsAppService : AppService, IProductVariantsAppService
    {
        private readonly IProductVariantRepository _productVariantRepository;
        private readonly IProductOrganizationUnitRepository _productOrganizationUnitRepository;
        private readonly IProductCostSnapshotRepository _productCostSnapshotRepository;
        private readonly IProductVariantPriceRepository _productVariantPriceRepository;
        private readonly IRepository<IngredientDefinition, Guid> _ingredientDefinitionRepository;
        private readonly IRepository<Ingredient, Guid> _ingredientRepository;
        private readonly IRepository<OrganizationUnit, Guid> _organizationUnitRepository;
        private readonly IRepository<ProductComponent, Guid> _productComponentRepository;
        private readonly IRepository<Product, Guid> _productRepository;
        private readonly ProductManager _productManager;
        private readonly ICurrentOrganizationUnit _currentOu;
        private readonly IDataFilter _dataFilter;

        public ProductVariantsAppService(
            IProductVariantRepository productVariantRepository,
            IProductOrganizationUnitRepository productOrganizationUnitRepository,
            IProductCostSnapshotRepository productCostSnapshotRepository,
            IProductVariantPriceRepository productVariantPriceRepository,
            IRepository<IngredientDefinition, Guid> ingredientDefinitionRepository,
            IRepository<Ingredient, Guid> ingredientRepository,
            IRepository<OrganizationUnit, Guid> organizationUnitRepository,
            IRepository<ProductComponent, Guid> productComponentRepository,
            IRepository<Product, Guid> productRepository,
            ProductManager productManager,
            ICurrentOrganizationUnit currentOu,
            IDataFilter dataFilter)
        {
            _productVariantRepository = productVariantRepository;
            _productOrganizationUnitRepository = productOrganizationUnitRepository;
            _productCostSnapshotRepository = productCostSnapshotRepository;
            _productVariantPriceRepository = productVariantPriceRepository;
            _ingredientDefinitionRepository = ingredientDefinitionRepository;
            _ingredientRepository = ingredientRepository;
            _organizationUnitRepository = organizationUnitRepository;
            _productComponentRepository = productComponentRepository;
            _productRepository = productRepository;
            _productManager = productManager;
            _currentOu = currentOu;
            _dataFilter = dataFilter;
        }

        public async Task<List<ProductVariantDto>> GetListAsync(Guid productId)
        {
            var variants = await _productVariantRepository.GetListByProductIdAsync(productId);

            var dtos = new List<ProductVariantDto>();
            foreach (var variant in variants.OrderBy(v => v.DisplayOrder))
            {
                dtos.Add(await MapToDtoAsync(variant));
            }

            return dtos;
        }

        [Authorize(Policy = ProductPermissions.Products.Create)]
        public async Task<ProductVariantDto> CreateAsync(Guid productId, CreateProductVariantDto input)
        {
            var variant = await _productManager.CreateVariantAsync(
                productId,
                input.Name,
                input.Code,
                input.Price,
                input.Unit,
                input.Currency
            );

            variant.SetDisplayOrder(input.DisplayOrder);

            await ValidateAndSetStockModeAsync(
                variant, input.StockMode, input.StockIngredientDefinitionId, input.StockQuantity, input.StockUnitCode);

            await _productVariantRepository.UpdateAsync(variant);

            return await MapToDtoAsync(variant);
        }

        [Authorize(Policy = ProductPermissions.Products.Update)]
        public async Task<ProductVariantDto> UpdateAsync(Guid id, UpdateProductVariantDto input)
        {
            var variant = await _productVariantRepository.GetAsync(id);

            variant.SetName(input.Name);
            variant.SetUnit(input.Unit);
            variant.SetDisplayOrder(input.DisplayOrder);

            await _productManager.SetProductPriceAsync(variant, input.Price, _currentOu.Id);

            await ValidateAndSetStockModeAsync(
                variant, input.StockMode, input.StockIngredientDefinitionId, input.StockQuantity, input.StockUnitCode);

            await _productVariantRepository.UpdateAsync(variant);

            return await MapToDtoAsync(variant);
        }

        [Authorize(Policy = ProductPermissions.Products.Delete)]
        public async Task DeleteAsync(Guid id)
        {
            await _productManager.DeleteVariantAsync(id);
        }

        [Authorize(Policy = ProductPermissions.Products.Update)]
        public async Task<ProductVariantDto> ActivateAsync(Guid id)
        {
            var variant = await _productVariantRepository.GetAsync(id);
            variant.Activate();
            await _productVariantRepository.UpdateAsync(variant);

            return await MapToDtoAsync(variant);
        }

        [Authorize(Policy = ProductPermissions.Products.Update)]
        public async Task<ProductVariantDto> DeactivateAsync(Guid id)
        {
            var variant = await _productVariantRepository.GetAsync(id);
            variant.Deactivate();
            await _productVariantRepository.UpdateAsync(variant);

            return await MapToDtoAsync(variant);
        }

        public async Task<List<Guid>> GetOrganizationUnitIdsAsync(Guid id)
        {
            await _productVariantRepository.GetAsync(id);

            using (_dataFilter.Disable<IMultiOrganizationUnit>())
            {
                var links = await _productOrganizationUnitRepository.GetListAsync(
                    x => x.ProductVariantId == id && x.IsAvailableForSale);
                return links.Select(x => x.OrganizationUnitId).ToList();
            }
        }

        [Authorize(Policy = ProductPermissions.Products.Update)]
        public async Task SetOrganizationUnitsAsync(Guid id, List<Guid> organizationUnitIds)
        {
            await _productVariantRepository.GetAsync(id);

            using (_dataFilter.Disable<IMultiOrganizationUnit>())
            {
                organizationUnitIds ??= new List<Guid>();

                var existingLinks = await _productOrganizationUnitRepository.GetListAsync(
                    x => x.ProductVariantId == id && x.IsAvailableForSale);
                var existingIds = existingLinks.Select(x => x.OrganizationUnitId).ToList();

                var toAdd = organizationUnitIds.Except(existingIds);
                var toRemove = existingIds.Except(organizationUnitIds);

                foreach (var organizationUnitId in toAdd)
                {
                    await _productManager.EnableForOrganizationUnitAsync(id, organizationUnitId);
                }

                foreach (var organizationUnitId in toRemove)
                {
                    await _productManager.DisableForOrganizationUnitAsync(id, organizationUnitId);
                }
            }
        }

        [Authorize(Policy = ProductPermissions.Products.ViewCostHistory)]
        public async Task<List<ProductCostSnapshotDto>> GetCostHistoryAsync(Guid id, DateTime? fromDate = null, DateTime? toDate = null)
        {
            await _productVariantRepository.GetAsync(id);

            var organizationUnitId = OrganizationUnitContextGuard.GetRequiredCurrentOrganizationUnitId(_currentOu);
            var snapshots = await _productCostSnapshotRepository.GetListAsync(organizationUnitId, id, fromDate, toDate);

            return snapshots.Select(s => new ProductCostSnapshotDto
            {
                ChangedAt = s.CreationTime,
                Cost = s.Cost,
                Currency = s.Currency,
                SourceRecipeVersionNumber = s.SourceRecipeVersionNumber
            }).ToList();
        }

        /// <summary>bkz. REST-180 - bir varyantın tanımlı TÜM şube+kanal fiyat override'ları.</summary>
        public async Task<List<ProductVariantPriceDto>> GetPricesAsync(Guid id)
        {
            await _productVariantRepository.GetAsync(id);

            var prices = await _productVariantPriceRepository.GetListByProductVariantIdAsync(id);

            var dtos = new List<ProductVariantPriceDto>();
            foreach (var price in prices)
            {
                dtos.Add(await MapToPriceDtoAsync(price));
            }

            return dtos
                .OrderBy(p => p.OrganizationUnitName)
                .ThenBy(p => p.SalesChannel)
                .ToList();
        }

        [Authorize(Policy = ProductPermissions.Products.Update)]
        public async Task<ProductVariantPriceDto> SetPriceAsync(Guid id, CreateOrUpdateProductVariantPriceDto input)
        {
            var price = await _productManager.SetVariantPriceForChannelAsync(
                id, input.OrganizationUnitId, (SalesChannel?)input.SalesChannel, input.Price);

            return await MapToPriceDtoAsync(price);
        }

        [Authorize(Policy = ProductPermissions.Products.Update)]
        public async Task DeletePriceAsync(Guid priceId)
        {
            await _productManager.DeleteVariantPriceAsync(priceId);
        }

        /// <summary>Bir kombo/set menü varyantının TÜM bileşenleri.</summary>
        public async Task<List<ProductComponentDto>> GetComponentsAsync(Guid compositeVariantId, Guid? organizationUnitId = null)
        {
            await _productVariantRepository.GetAsync(compositeVariantId);

            var components = await _productComponentRepository.GetListAsync(c => c.ProductVariantId == compositeVariantId);

            var dtos = new List<ProductComponentDto>();
            foreach (var component in components)
            {
                dtos.Add(await MapToComponentDtoAsync(component, organizationUnitId ?? _currentOu.Id));
            }

            return dtos;
        }

        /// <summary>
        /// bkz. REST-184 - TAM liste gönderilir, tam replace uygulanır (Recipe.SetOrganizationUnits
        /// İLE AYNI desen). Kaydetmeden ÖNCE dairesel/aşırı derin referans BFS ile doğrulanır -
        /// RecipeAppService.EnsureNoCircularOrExcessiveDepthSubRecipeReferencesAsync İLE AYNI desen.
        /// </summary>
        [Authorize(Policy = ProductPermissions.Products.Update)]
        public async Task<List<ProductComponentDto>> SetComponentsAsync(Guid compositeVariantId, List<SetProductComponentDto> components)
        {
            await _productVariantRepository.GetAsync(compositeVariantId);
            components ??= new List<SetProductComponentDto>();

            await EnsureNoCircularOrExcessiveDepthComponentReferencesAsync(
                compositeVariantId, components.Select(c => c.ComponentProductVariantId));

            var existingComponents = await _productComponentRepository.GetListAsync(c => c.ProductVariantId == compositeVariantId);
            var submittedVariantIds = components.Select(c => c.ComponentProductVariantId).ToHashSet();

            foreach (var toRemove in existingComponents.Where(c => !submittedVariantIds.Contains(c.ComponentProductVariantId)))
            {
                await _productComponentRepository.DeleteAsync(toRemove);
            }

            var finalComponents = new List<ProductComponent>();
            foreach (var input in components)
            {
                var existing = existingComponents.FirstOrDefault(c => c.ComponentProductVariantId == input.ComponentProductVariantId);
                if (existing != null)
                {
                    existing.SetQuantity(input.Quantity);
                    await _productComponentRepository.UpdateAsync(existing);
                    finalComponents.Add(existing);
                }
                else
                {
                    var created = new ProductComponent(GuidGenerator.Create(), compositeVariantId, input.ComponentProductVariantId, input.Quantity);
                    await _productComponentRepository.InsertAsync(created);
                    finalComponents.Add(created);
                }
            }

            var dtos = new List<ProductComponentDto>();
            foreach (var component in finalComponents)
            {
                dtos.Add(await MapToComponentDtoAsync(component));
            }

            return dtos;
        }

        /// <summary>
        /// bkz. RecipeAppService.EnsureNoCircularOrExcessiveDepthSubRecipeReferencesAsync İLE AYNI
        /// BFS deseni - "productVariantId'ye geri dönülebiliyor mu" ve "azami derinlik aşıldı mı"
        /// kontrol edilir. Aynı düğüme birden fazla yoldan ulaşmak (elmas bağımlılık) döngü DEĞİLDİR;
        /// global visited set bunu güvenle bir kez işleyip atlar.
        /// </summary>
        private async Task EnsureNoCircularOrExcessiveDepthComponentReferencesAsync(Guid productVariantId, IEnumerable<Guid> directComponentIds)
        {
            const int maxDepth = 5;

            var queue = new Queue<(Guid Id, int Depth)>(directComponentIds.Distinct().Select(id => (id, 1)));
            var visited = new HashSet<Guid>();

            while (queue.Count > 0)
            {
                var (currentId, depth) = queue.Dequeue();

                if (currentId == productVariantId)
                {
                    throw new BusinessException(ProductErrorCodes.CircularComponentReference)
                        .WithData("ProductVariantId", productVariantId);
                }

                if (depth > maxDepth)
                {
                    throw new BusinessException(ProductErrorCodes.ComponentDepthExceeded)
                        .WithData("MaxDepth", maxDepth);
                }

                if (!visited.Add(currentId))
                {
                    continue;
                }

                var nestedComponents = await _productComponentRepository.GetListAsync(c => c.ProductVariantId == currentId);
                foreach (var nested in nestedComponents)
                {
                    queue.Enqueue((nested.ComponentProductVariantId, depth + 1));
                }
            }
        }

        private async Task<ProductComponentDto> MapToComponentDtoAsync(ProductComponent component, Guid? organizationUnitId = null)
        {
            var dto = new ProductComponentDto
            {
                Id = component.Id,
                ComponentProductVariantId = component.ComponentProductVariantId,
                Quantity = component.Quantity
            };

            var componentVariant = await _productVariantRepository.FindAsync(component.ComponentProductVariantId);
            if (componentVariant != null)
            {
                var componentProduct = await _productRepository.FindAsync(componentVariant.ProductId);
                dto.ComponentProductVariantName = componentProduct != null
                    ? BuildVariantDisplayName(componentProduct.Name, componentVariant.Name)
                    : componentVariant.Code;

                // Reçeteli ürünlerin maliyeti ProductOrganizationUnit'te tutulur. Doğrudan stok bağlı
                // ürünler ise bu alanı hiç yazmaz; maliyetleri şubedeki Ingredient.UnitCost'tan gelir.
                // Kombo bileşeni de olabileceğinden maliyet, bileşenin stok moduna göre çözülür.
                if (organizationUnitId.HasValue)
                {
                    var resolvedCost = await ResolveVariantCostAsync(
                        componentVariant, organizationUnitId.Value, new HashSet<Guid>(), 0);
                    dto.ComponentCost = resolvedCost?.Cost;
                    dto.CostCurrency = resolvedCost?.Currency;
                }
            }

            return dto;
        }

        /// <summary>
        /// Bir varyantın tek satış birimi maliyetini, stok modunun gerçek maliyet kaynağından çözer.
        /// Kombo maliyeti kalıcı olarak ProductOrganizationUnit.Cost'a yazılmaz; bileşenlerin güncel
        /// maliyetlerinden dinamik türetildiği için iç içe kombolar da burada özyinelemeli hesaplanır.
        /// </summary>
        private async Task<ResolvedVariantCost?> ResolveVariantCostAsync(
            ProductVariant variant,
            Guid organizationUnitId,
            HashSet<Guid> path,
            int depth)
        {
            const int maxDepth = 5;
            if (depth > maxDepth || !path.Add(variant.Id))
            {
                return null;
            }

            try
            {
                switch (variant.StockMode)
                {
                    case ProductStockMode.Recipe:
                        using (_dataFilter.Disable<IMultiOrganizationUnit>())
                        {
                            var branchRecord = await _productOrganizationUnitRepository.FirstOrDefaultAsync(
                                x => x.ProductVariantId == variant.Id && x.OrganizationUnitId == organizationUnitId);
                            return branchRecord?.Cost.HasValue == true
                                ? new ResolvedVariantCost(branchRecord.Cost.Value, branchRecord.Currency)
                                : null;
                        }

                    case ProductStockMode.DirectStockLink:
                        if (!variant.StockIngredientDefinitionId.HasValue
                            || !variant.StockQuantity.HasValue
                            || string.IsNullOrWhiteSpace(variant.StockUnitCode))
                        {
                            return null;
                        }

                        using (_dataFilter.Disable<IMultiOrganizationUnit>())
                        {
                            var ingredient = await _ingredientRepository.FirstOrDefaultAsync(
                                x => x.IngredientDefinitionId == variant.StockIngredientDefinitionId.Value
                                     && x.OrganizationUnitId == organizationUnitId
                                     && x.IsActive);
                            if (ingredient == null)
                            {
                                return null;
                            }

                            var definition = await _ingredientDefinitionRepository.FindAsync(
                                variant.StockIngredientDefinitionId.Value);
                            if (definition == null)
                            {
                                return null;
                            }

                            var quantityInBaseUnit = definition.ConvertToBaseUnit(
                                variant.StockQuantity.Value, variant.StockUnitCode);
                            return new ResolvedVariantCost(quantityInBaseUnit * ingredient.UnitCost, ingredient.Currency);
                        }

                    case ProductStockMode.Composite:
                        var components = await _productComponentRepository.GetListAsync(
                            x => x.ProductVariantId == variant.Id);
                        if (components.Count == 0)
                        {
                            return null;
                        }

                        decimal compositeCost = 0;
                        string? currency = null;
                        foreach (var component in components)
                        {
                            var componentVariant = await _productVariantRepository.FindAsync(
                                component.ComponentProductVariantId);
                            if (componentVariant == null)
                            {
                                return null;
                            }

                            var componentCost = await ResolveVariantCostAsync(
                                componentVariant, organizationUnitId, path, depth + 1);
                            if (componentCost == null || (currency != null && componentCost.Currency != currency))
                            {
                                return null;
                            }

                            currency ??= componentCost.Currency;
                            compositeCost += component.Quantity * componentCost.Cost;
                        }

                        return new ResolvedVariantCost(compositeCost, currency ?? variant.Currency);

                    case ProductStockMode.None:
                        return new ResolvedVariantCost(0m, variant.Currency);

                    default:
                        return null;
                }
            }
            finally
            {
                path.Remove(variant.Id);
            }
        }

        private sealed record ResolvedVariantCost(decimal Cost, string? Currency);

        private static string BuildVariantDisplayName(string? productName, string? variantName)
        {
            return variantName != null ? $"{productName} - {variantName}" : productName ?? string.Empty;
        }

        private async Task<ProductVariantPriceDto> MapToPriceDtoAsync(ProductVariantPrice price)
        {
            var dto = ObjectMapper.Map<ProductVariantPrice, ProductVariantPriceDto>(price);
            dto.SalesChannel = (int?)price.SalesChannel;

            var organizationUnit = await _organizationUnitRepository.FindAsync(price.OrganizationUnitId);
            dto.OrganizationUnitName = organizationUnit?.DisplayName ?? string.Empty;

            return dto;
        }

        private async Task<ProductVariantDto> MapToDtoAsync(ProductVariant variant)
        {
            var dto = ObjectMapper.Map<ProductVariant, ProductVariantDto>(variant);

            if (variant.StockIngredientDefinitionId.HasValue)
            {
                var definition = await _ingredientDefinitionRepository.FindAsync(variant.StockIngredientDefinitionId.Value);
                dto.StockIngredientDefinitionName = definition?.Name;
            }

            return dto;
        }

        /// <summary>bkz. ProductsAppService.ValidateAndSetStockModeAsync - aynı cross-module doğrulama.</summary>
        private async Task ValidateAndSetStockModeAsync(
            ProductVariant productVariant,
            ProductStockMode stockMode,
            Guid? ingredientDefinitionId,
            decimal? quantity,
            string? unitCode)
        {
            if (stockMode == ProductStockMode.DirectStockLink && ingredientDefinitionId.HasValue)
            {
                var definition = await _ingredientDefinitionRepository.FindAsync(ingredientDefinitionId.Value);
                if (definition == null)
                {
                    throw new BusinessException(ProductErrorCodes.StockIngredientDefinitionNotFound)
                        .WithData("IngredientDefinitionId", ingredientDefinitionId.Value);
                }

                if (!string.IsNullOrWhiteSpace(unitCode))
                {
                    var validUnits = definition.GetRecipeUnits().Select(u => u.Code).ToList();
                    if (!validUnits.Contains(unitCode))
                    {
                        throw new BusinessException(ProductErrorCodes.StockUnitIncompatible)
                            .WithData("UnitCode", unitCode)
                            .WithData("IngredientName", definition.Name);
                    }
                }
            }

            productVariant.SetStockMode(stockMode, ingredientDefinitionId, quantity, unitCode);
        }
    }
}
