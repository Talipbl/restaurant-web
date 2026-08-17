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
        private readonly IRepository<OrganizationUnit, Guid> _organizationUnitRepository;
        private readonly ProductManager _productManager;
        private readonly ICurrentOrganizationUnit _currentOu;
        private readonly IDataFilter _dataFilter;

        public ProductVariantsAppService(
            IProductVariantRepository productVariantRepository,
            IProductOrganizationUnitRepository productOrganizationUnitRepository,
            IProductCostSnapshotRepository productCostSnapshotRepository,
            IProductVariantPriceRepository productVariantPriceRepository,
            IRepository<IngredientDefinition, Guid> ingredientDefinitionRepository,
            IRepository<OrganizationUnit, Guid> organizationUnitRepository,
            ProductManager productManager,
            ICurrentOrganizationUnit currentOu,
            IDataFilter dataFilter)
        {
            _productVariantRepository = productVariantRepository;
            _productOrganizationUnitRepository = productOrganizationUnitRepository;
            _productCostSnapshotRepository = productCostSnapshotRepository;
            _productVariantPriceRepository = productVariantPriceRepository;
            _ingredientDefinitionRepository = ingredientDefinitionRepository;
            _organizationUnitRepository = organizationUnitRepository;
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
