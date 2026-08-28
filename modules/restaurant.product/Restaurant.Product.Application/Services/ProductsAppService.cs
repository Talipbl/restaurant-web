using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.Localization;
using Restaurant.Inventory.Entities;
using Restaurant.Products.Dtos;
using Restaurant.Products.Entities;
using Restaurant.Products.Enums;
using Restaurant.Products.Permissions;
using Restaurant.Products.Repositories;
using Restaurant.Products.Settings;
using Restaurant.Recipes.Repositories;
using Restaurant.Shared.Data;
using Restaurant.Shared.Enums;
using Restaurant.Shared.Features;
using Restaurant.Shared.Localization;
using Restaurant.Shared.Organizations;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Volo.Abp;
using Volo.Abp.Application.Dtos;
using Volo.Abp.Data;
using Volo.Abp.Domain.Repositories;
using Volo.Abp.Settings;

namespace Restaurant.Products.Services
{
    public class ProductsAppService : AppService, IProductsAppService
    {
        private readonly IProductRepository _productRepository;
        private readonly IProductVariantRepository _productVariantRepository;
        private readonly IRepository<ProductCategory, Guid> _categoryRepository;
        private readonly IRepository<ProductOrganizationUnit, Guid> _productOrganizationUnitRepository;
        private readonly IRepository<IngredientDefinition, Guid> _ingredientDefinitionRepository;
        private readonly IProductCostSnapshotRepository _productCostSnapshotRepository;
        private readonly IRepository<ProductModifierGroupAssignment, Guid> _productModifierGroupAssignmentRepository;
        private readonly IRepository<ModifierGroup, Guid> _modifierGroupRepository;
        private readonly IRepository<ModifierOption, Guid> _modifierOptionRepository;
        private readonly IRepository<ModifierOptionOrganizationUnit, Guid> _modifierOptionOrganizationUnitRepository;
        private readonly ProductManager _productManager;
        private readonly ICurrentOrganizationUnit _currentOu;
        private readonly IDataFilter _dataFilter;
        private readonly IRecipeRepository _recipeRepository;
        private readonly ProductVariantCostResolver _productVariantCostResolver;
        private readonly IStringLocalizer<SharedResource> _sharedLocalizer;

        public ProductsAppService(
            IProductRepository productRepository,
            IProductVariantRepository productVariantRepository,
            IRepository<ProductCategory, Guid> categoryRepository,
            IRepository<ProductOrganizationUnit, Guid> productOrganizationUnitRepository,
            IRepository<IngredientDefinition, Guid> ingredientDefinitionRepository,
            IProductCostSnapshotRepository productCostSnapshotRepository,
            IRepository<ProductModifierGroupAssignment, Guid> productModifierGroupAssignmentRepository,
            IRepository<ModifierGroup, Guid> modifierGroupRepository,
            IRepository<ModifierOption, Guid> modifierOptionRepository,
            IRepository<ModifierOptionOrganizationUnit, Guid> modifierOptionOrganizationUnitRepository,
            ProductManager productManager,
            ICurrentOrganizationUnit currentOu,
            IDataFilter dataFilter,
            IRecipeRepository recipeRepository,
            ProductVariantCostResolver productVariantCostResolver,
            IStringLocalizer<SharedResource> sharedLocalizer)
        {
            _productRepository = productRepository;
            _productVariantRepository = productVariantRepository;
            _categoryRepository = categoryRepository;
            _productOrganizationUnitRepository = productOrganizationUnitRepository;
            _ingredientDefinitionRepository = ingredientDefinitionRepository;
            _productCostSnapshotRepository = productCostSnapshotRepository;
            _productModifierGroupAssignmentRepository = productModifierGroupAssignmentRepository;
            _modifierGroupRepository = modifierGroupRepository;
            _modifierOptionRepository = modifierOptionRepository;
            _modifierOptionOrganizationUnitRepository = modifierOptionOrganizationUnitRepository;
            _productManager = productManager;
            _currentOu = currentOu;
            _dataFilter = dataFilter;
            _recipeRepository = recipeRepository;
            _productVariantCostResolver = productVariantCostResolver;
            _sharedLocalizer = sharedLocalizer;
        }

        public async Task<ProductDto> GetAsync(Guid id)
        {
            var product = await _productRepository.GetAsync(id);
            return await MapToProductDtoAsync(product);
        }

        public async Task<PagedResultDto<ProductDto>> GetListAsync(GetProductListInput input)
        {
            var totalCount = await _productRepository.GetCountAsync(
                categoryIds: input.CategoryIds,
                isActive: input.IsActive,
                isAvailableInMenu: input.IsAvailableInMenu,
                filter: input.Filter,
                organizationUnitId: _currentOu.Id);

            var products = await _productRepository.GetListAsync(
                categoryIds: input.CategoryIds,
                isActive: input.IsActive,
                isAvailableInMenu: input.IsAvailableInMenu,
                filter: input.Filter,
                organizationUnitId: _currentOu.Id,
                sorting: input.Sorting,
                skipCount: input.SkipCount,
                maxResultCount: input.MaxResultCount);

            var dtos = new List<ProductDto>();
            foreach (var product in products)
            {
                dtos.Add(await MapToProductDtoAsync(
                    product,
                    variants: product.Variants,
                    salesChannel: (SalesChannel?)input.SalesChannel));
            }

            return new PagedResultDto<ProductDto>(totalCount, dtos);
        }

        /// <summary>
        /// bkz. REST-203 - artık Product değil, aktif ProductVariant'ları döner (Id = ProductVariant.Id) -
        /// Recipe'nin OutputProductVariantId seçicisi ve benzeri cross-module tüketiciler bunu kullanır.
        /// </summary>
        public async Task<List<ProductLookupDto>> GetLookupAsync()
        {
            var variants = await _productVariantRepository.GetActiveListWithProductAsync();

            if (variants.Count == 0)
            {
                return new List<ProductLookupDto>();
            }

            var productIds = variants.Select(v => v.ProductId).Distinct().ToList();
            var productDict = (await _productRepository.GetListAsync(p => productIds.Contains(p.Id)))
                .ToDictionary(p => p.Id);

            // Varyant kendi başına aktif olsa bile, sahibi Product pasifse görünmemeli (Product.Deactivate
            // ailenin tamamını gizler - bkz. eski Product.IsActive filtresi, aynı davranış korunuyor).
            return variants
                .Where(v => productDict.TryGetValue(v.ProductId, out var owner) && owner.IsActive)
                .Select(v => new ProductLookupDto
                {
                    Id = v.Id,
                    ProductId = v.ProductId,
                    Name = BuildVariantDisplayName(productDict[v.ProductId].Name, v.Name),
                    Code = v.Code,
                    Price = v.Price,
                    StockMode = v.StockMode
                }).ToList();
        }

        /// <summary>bkz. REST-265 - ürün kotası: mevcut ürünler asla etkilenmez, yalnızca YENİ oluşturma reddedilir.</summary>
        [Authorize(Policy = ProductPermissions.Products.Create)]
        public async Task<ProductDto> CreateAsync(CreateProductDto input)
        {
            var currentProductCount = await _productRepository.GetCountAsync();
            await QuotaGuard.EnsureNotExceededAsync(
                FeatureChecker, QuotaFeatures.MaxProducts, (int)currentProductCount, _sharedLocalizer["Feature:Quotas.MaxProducts"].Value);

            var currency = input.Currency ?? await SettingProvider.GetOrNullAsync(ProductSettings.DefaultCurrency) ?? "TRY";

            // ProductManager ile oluştur (validation dahil) - Product + varsayılan ProductVariant TEK çağrıda.
            var (product, defaultVariant) = await _productManager.CreateProductAsync(
                input.Name,
                input.Code,
                input.CategoryId,
                input.Price,
                input.Unit,
                currency
            );

            product.SetDescription(input.Description);
            product.SetImageUrl(input.ImageUrl);
            product.SetDisplayOrder(input.DisplayOrder);
            product.SetTaxRate(input.TaxRate);

            if (!input.IsAvailableInMenu)
                product.HideFromMenu();

            await ValidateAndSetStockModeAsync(
                defaultVariant, input.StockMode, input.StockIngredientDefinitionId, input.StockQuantity, input.StockUnitCode);

            await _productRepository.UpdateAsync(product);
            await _productVariantRepository.UpdateAsync(defaultVariant);

            // Şube seçilmemişse, oluşturan kullanıcının o anki şubesinde otomatik aç.
            var organizationUnitIds = input.OrganizationUnitIds != null && input.OrganizationUnitIds.Any()
                ? input.OrganizationUnitIds
                : (_currentOu.Id.HasValue ? new List<Guid> { _currentOu.Id.Value } : new List<Guid>());

            foreach (var organizationUnitId in organizationUnitIds)
            {
                await _productManager.EnableForOrganizationUnitAsync(defaultVariant.Id, organizationUnitId);
            }

            return await MapToProductDtoAsync(product, defaultVariant);
        }

        [Authorize(Policy = ProductPermissions.Products.Update)]
        public async Task<ProductDto> UpdateAsync(Guid id, UpdateProductDto input)
        {
            var product = await _productRepository.GetAsync(id);
            var defaultVariant = await _productManager.GetDefaultVariantAsync(id);

            // Kategori kontrolü
            if (product.CategoryId != input.CategoryId)
            {
                var categoryExists = await _categoryRepository.AnyAsync(c => c.Id == input.CategoryId && c.IsActive);
                if (!categoryExists)
                {
                    throw new BusinessException(ProductErrorCodes.CategoryNotFound)
                        .WithData("CategoryId", input.CategoryId);
                }
                product.SetCategory(input.CategoryId);
            }

            // Temel bilgileri güncelle
            product.SetName(input.Name);
            product.SetDescription(input.Description);
            product.SetImageUrl(input.ImageUrl);
            product.SetDisplayOrder(input.DisplayOrder);
            product.SetTaxRate(input.TaxRate);

            defaultVariant.SetUnit(input.Unit);

            // Kar marjı doğrulaması dahil fiyat güncellemesi (o anki şubenin maliyetine göre)
            await _productManager.SetProductPriceAsync(defaultVariant, input.Price, _currentOu.Id);

            await ValidateAndSetStockModeAsync(
                defaultVariant, input.StockMode, input.StockIngredientDefinitionId, input.StockQuantity, input.StockUnitCode);

            if (input.IsAvailableInMenu)
            {
                product.ShowInMenu();
            }
            else
            {
                product.HideFromMenu();
            }

            await _productRepository.UpdateAsync(product);
            await _productVariantRepository.UpdateAsync(defaultVariant);

            return await MapToProductDtoAsync(product, defaultVariant);
        }

        [Authorize(Policy = ProductPermissions.Products.Delete)]
        public async Task DeleteAsync(Guid id)
        {
            var defaultVariant = await _productManager.GetDefaultVariantAsync(id);

            var activeRecipes = await _recipeRepository.GetListAsync(productVariantId: defaultVariant.Id, isActive: true);

            if (activeRecipes.Count > 0)
            {
                throw new BusinessException(ProductErrorCodes.ProductHasActiveRecipe)
                    .WithData("ProductId", id)
                    .WithData("RecipeNames", string.Join(", ", activeRecipes.Select(r => r.Name ?? r.Id.ToString())));
            }

            // Product silinince Variants (FK Cascade) ve ona bağlı ProductOrganizationUnits de
            // silinir - bkz. ProductDbContextModelCreatingExtensions.
            await _productRepository.DeleteAsync(id);
        }

        [Authorize(Policy = ProductPermissions.Products.Update)]
        public async Task<ProductDto> ActivateAsync(Guid id)
        {
            var product = await _productRepository.GetAsync(id);
            product.Activate();
            await _productRepository.UpdateAsync(product);

            return await MapToProductDtoAsync(product);
        }

        [Authorize(Policy = ProductPermissions.Products.Update)]
        public async Task<ProductDto> DeactivateAsync(Guid id)
        {
            var product = await _productRepository.GetAsync(id);
            product.Deactivate();
            await _productRepository.UpdateAsync(product);

            return await MapToProductDtoAsync(product);
        }

        [Authorize(Policy = ProductPermissions.Products.ViewCostHistory)]
        public async Task<List<ProductCostSnapshotDto>> GetCostHistoryAsync(Guid id, DateTime? fromDate = null, DateTime? toDate = null)
        {
            var organizationUnitId = OrganizationUnitContextGuard.GetRequiredCurrentOrganizationUnitId(_currentOu);
            var defaultVariant = await _productManager.GetDefaultVariantAsync(id);

            var snapshots = await _productCostSnapshotRepository.GetListAsync(organizationUnitId, defaultVariant.Id, fromDate, toDate);

            return snapshots.Select(s => new ProductCostSnapshotDto
            {
                ChangedAt = s.CreationTime,
                Cost = s.Cost,
                Currency = s.Currency,
                SourceRecipeVersionNumber = s.SourceRecipeVersionNumber
            }).ToList();
        }

        /// <summary>bkz. REST-183 - ProductVariantsAppService.GetOrganizationUnitIdsAsync İLE AYNI desen.</summary>
        public async Task<List<Guid>> GetModifierGroupIdsAsync(Guid id)
        {
            await _productRepository.GetAsync(id);

            var assignments = await _productModifierGroupAssignmentRepository.GetListAsync(a => a.ProductId == id);
            return assignments.Select(a => a.ModifierGroupId).ToList();
        }

        /// <summary>Diff-based set - ProductVariantsAppService.SetOrganizationUnitsAsync İLE AYNI desen.</summary>
        [Authorize(Policy = ProductPermissions.Products.Update)]
        public async Task SetModifierGroupsAsync(Guid id, List<Guid> modifierGroupIds)
        {
            await _productRepository.GetAsync(id);
            modifierGroupIds ??= new List<Guid>();

            var existingAssignments = await _productModifierGroupAssignmentRepository.GetListAsync(a => a.ProductId == id);
            var existingIds = existingAssignments.Select(a => a.ModifierGroupId).ToList();

            var toAdd = modifierGroupIds.Except(existingIds);
            var toRemove = existingAssignments.Where(a => !modifierGroupIds.Contains(a.ModifierGroupId));

            foreach (var modifierGroupId in toAdd)
            {
                await _productModifierGroupAssignmentRepository.InsertAsync(
                    new ProductModifierGroupAssignment(GuidGenerator.Create(), id, modifierGroupId));
            }

            foreach (var assignment in toRemove)
            {
                await _productModifierGroupAssignmentRepository.DeleteAsync(assignment);
            }
        }

        /// <summary>
        /// bkz. REST-183b - sipariş satırı eklerken kullanılan, ŞUBEYE göre çözümlenmiş modifier
        /// grupları: yalnızca o şubede IsAvailableForSale=true olan opsiyonlar döner, ExtraCharge
        /// o şubenin değeriyle doludur. GetModifierGroupIdsAsync/SetModifierGroupsAsync (atama
        /// yönetimi) İLE KARIŞTIRILMAMALI - bu metod salt-okunur, sipariş akışı için.
        /// </summary>
        public async Task<List<ModifierGroupDto>> GetModifierGroupsForBranchAsync(Guid id, Guid organizationUnitId)
        {
            await _productRepository.GetAsync(id);

            var assignedGroupIds = (await _productModifierGroupAssignmentRepository.GetListAsync(
                a => a.ProductId == id)).Select(a => a.ModifierGroupId).ToList();

            if (assignedGroupIds.Count == 0)
            {
                return new List<ModifierGroupDto>();
            }

            var groups = await _modifierGroupRepository.GetListAsync(g => assignedGroupIds.Contains(g.Id) && g.IsActive);
            var groupIds = groups.Select(g => g.Id).ToHashSet();

            var options = await _modifierOptionRepository.GetListAsync(o => groupIds.Contains(o.ModifierGroupId));
            var optionIds = options.Select(o => o.Id).ToHashSet();

            List<ModifierOptionOrganizationUnit> branchSettings;
            using (_dataFilter.Disable<IMultiOrganizationUnit>())
            {
                branchSettings = await _modifierOptionOrganizationUnitRepository.GetListAsync(
                    x => optionIds.Contains(x.ModifierOptionId) && x.OrganizationUnitId == organizationUnitId && x.IsAvailableForSale);
            }

            var branchSettingsByOptionId = branchSettings.ToDictionary(x => x.ModifierOptionId);

            var dtos = new List<ModifierGroupDto>();
            foreach (var group in groups.OrderBy(g => g.DisplayOrder))
            {
                var dto = new ModifierGroupDto
                {
                    Id = group.Id,
                    Name = group.Name,
                    Code = group.Code,
                    IsRequired = group.IsRequired,
                    SelectionType = (int)group.SelectionType,
                    DisplayOrder = group.DisplayOrder,
                    IsActive = group.IsActive
                };

                var availableOptions = options
                    .Where(o => o.ModifierGroupId == group.Id && branchSettingsByOptionId.ContainsKey(o.Id))
                    .OrderBy(o => o.DisplayOrder);

                foreach (var option in availableOptions)
                {
                    dto.Options.Add(new ModifierOptionDto
                    {
                        Id = option.Id,
                        Name = option.Name,
                        DisplayOrder = option.DisplayOrder,
                        ExtraCharge = branchSettingsByOptionId[option.Id].ExtraCharge
                    });
                }

                dtos.Add(dto);
            }

            return dtos;
        }

        private async Task<ProductDto> MapToProductDtoAsync(
            Product product,
            ProductVariant? defaultVariant = null,
            IReadOnlyCollection<ProductVariant>? variants = null,
            SalesChannel? salesChannel = null)
        {
            var dto = ObjectMapper.Map<Product, ProductDto>(product);

            if (variants != null)
            {
                dto.Variants = ObjectMapper.Map<List<ProductVariant>, List<ProductVariantDto>>(
                    variants.OrderBy(v => v.DisplayOrder).ToList());
            }

            // Category name (cross-module data)
            var category = await _categoryRepository.GetAsync(product.CategoryId);
            dto.CategoryName = category.Name;

            // ProductVariant'tan okunuyor - tek varyantlı ürünlerde bu dışarıya eskisiyle AYNI
            // görünür (varyant kavramı kullanıcı için görünmez kalır).
            defaultVariant ??= variants?.SingleOrDefault(v => v.IsDefault)
                ?? await _productManager.GetDefaultVariantAsync(product.Id);

            dto.Price = _currentOu.Id.HasValue
                ? await _productManager.GetEffectivePriceAsync(defaultVariant, _currentOu.Id.Value, salesChannel)
                : defaultVariant.Price;
            dto.Currency = defaultVariant.Currency;
            dto.Unit = defaultVariant.Unit;
            dto.StockMode = defaultVariant.StockMode;
            dto.StockIngredientDefinitionId = defaultVariant.StockIngredientDefinitionId;
            dto.StockQuantity = defaultVariant.StockQuantity;
            dto.StockUnitCode = defaultVariant.StockUnitCode;

            // bkz. REST-181
            dto.EffectiveTaxRate = await _productManager.GetEffectiveTaxRateAsync(product);

            // Maliyet, stok modunun gerçek kaynağından aktif şube için çözülür.
            if (_currentOu.Id.HasValue)
            {
                var resolvedCost = await _productVariantCostResolver.ResolveAsync(defaultVariant, _currentOu.Id.Value);

                // bkz. REST-181 - kâr marjı/tutarı NET fiyat üzerinden (Price artık BRÜT, Cost hep NET'ti).
                var netPrice = defaultVariant.Price / (1 + dto.EffectiveTaxRate / 100m);
                ApplyCost(dto, netPrice, resolvedCost?.Cost);
            }

            // bkz. REST-200: StockIngredientDefinitionId doluysa (DirectStockLink) cross-module isim gösterimi.
            if (defaultVariant.StockIngredientDefinitionId.HasValue)
            {
                var definition = await _ingredientDefinitionRepository.FindAsync(defaultVariant.StockIngredientDefinitionId.Value);
                dto.StockIngredientDefinitionName = definition?.Name;
            }

            return dto;
        }

        /// <summary>
        /// bkz. REST-200: StockMode=DirectStockLink için hedef tanımın var olduğunu ve
        /// StockUnitCode'un o tanım için geçerli bir birim olduğunu (Recipe modülündeki
        /// GetRecipeUnits() doğrulamasıyla AYNI desen) doğrular - cross-module olduğundan burada,
        /// Application katmanında yapılır. Domain (ProductVariant.SetStockMode) yalnızca yapısal
        /// kuralları (hangi alanların dolu/boş olması gerektiğini) zorlar.
        /// </summary>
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

                // Boş/eksik unitCode burada DEĞİL, ProductVariant.SetStockMode'daki DirectStockLinkRequiresUnitCode
                // ile yakalanır - burası yalnızca DOLU ama tanım için GEÇERSİZ bir birimi reddeder.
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

        private static string BuildVariantDisplayName(string? productName, string? variantName)
        {
            return variantName != null ? $"{productName} - {variantName}" : productName ?? string.Empty;
        }

        /// <summary>bkz. REST-181 - netPrice, KDV'nin AYRIŞTIRILMIŞ hali (Price artık her zaman BRÜT); Cost zaten NET (Faz 2) - ikisi aynı birimde karşılaştırılır.</summary>
        private static void ApplyCost(ProductDto dto, decimal netPrice, decimal? cost)
        {
            dto.Cost = cost;

            if (cost.HasValue && cost.Value > 0)
            {
                dto.ProfitMargin = ((netPrice - cost.Value) / cost.Value) * 100;
                dto.ProfitAmount = netPrice - cost.Value;
            }
        }
    }
}
