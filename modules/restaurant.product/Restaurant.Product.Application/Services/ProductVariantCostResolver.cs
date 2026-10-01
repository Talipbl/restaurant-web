using Restaurant.Inventory.Entities;
using Restaurant.Products.Entities;
using Restaurant.Products.Enums;
using Restaurant.Products.Repositories;
using Restaurant.Shared.Data;
using Restaurant.Shared.Organizations;
using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Volo.Abp.Data;
using Volo.Abp.DependencyInjection;
using Volo.Abp.Domain.Repositories;

namespace Restaurant.Products.Services
{
    /// <summary>
    /// Bir varyantın şube bazlı güncel maliyetini stok modunun gerçek kaynağından çözer.
    /// Reçeteli ürünler ProductOrganizationUnit'teki maliyeti, doğrudan stok bağlantıları
    /// Ingredient.UnitCost'u, kombo ürünler ise alt bileşenlerin güncel toplamını kullanır.
    /// </summary>
    public class ProductVariantCostResolver : ITransientDependency
    {
        private readonly IProductOrganizationUnitRepository _productOrganizationUnitRepository;
        private readonly IRepository<IngredientDefinition, Guid> _ingredientDefinitionRepository;
        private readonly IRepository<Ingredient, Guid> _ingredientRepository;
        private readonly IProductVariantRepository _productVariantRepository;
        private readonly IRepository<ProductComponent, Guid> _productComponentRepository;
        private readonly IDataFilter _dataFilter;

        public ProductVariantCostResolver(
            IProductOrganizationUnitRepository productOrganizationUnitRepository,
            IRepository<IngredientDefinition, Guid> ingredientDefinitionRepository,
            IRepository<Ingredient, Guid> ingredientRepository,
            IProductVariantRepository productVariantRepository,
            IRepository<ProductComponent, Guid> productComponentRepository,
            IDataFilter dataFilter)
        {
            _productOrganizationUnitRepository = productOrganizationUnitRepository;
            _ingredientDefinitionRepository = ingredientDefinitionRepository;
            _ingredientRepository = ingredientRepository;
            _productVariantRepository = productVariantRepository;
            _productComponentRepository = productComponentRepository;
            _dataFilter = dataFilter;
        }

        public async Task<ResolvedProductVariantCost?> ResolveAsync(ProductVariant variant, Guid organizationUnitId)
        {
            return await ResolveInternalAsync(variant, organizationUnitId, new HashSet<Guid>(), 0);
        }

        private async Task<ResolvedProductVariantCost?> ResolveInternalAsync(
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
                                ? new ResolvedProductVariantCost(branchRecord.Cost.Value, branchRecord.Currency)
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
                            return new ResolvedProductVariantCost(quantityInBaseUnit * ingredient.UnitCost, ingredient.Currency);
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

                            var componentCost = await ResolveInternalAsync(
                                componentVariant, organizationUnitId, path, depth + 1);
                            if (componentCost == null || (currency != null && componentCost.Currency != currency))
                            {
                                return null;
                            }

                            currency ??= componentCost.Currency;
                            compositeCost += component.Quantity * componentCost.Cost;
                        }

                        return new ResolvedProductVariantCost(compositeCost, currency ?? variant.Currency);

                    case ProductStockMode.None:
                        return new ResolvedProductVariantCost(0m, variant.Currency);

                    default:
                        return null;
                }
            }
            finally
            {
                path.Remove(variant.Id);
            }
        }
    }

    public sealed record ResolvedProductVariantCost(decimal Cost, string? Currency);
}
