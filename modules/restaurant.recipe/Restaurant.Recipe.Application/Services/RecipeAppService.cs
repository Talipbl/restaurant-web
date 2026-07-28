using Microsoft.AspNetCore.Authorization;
using Restaurant.Inventory.Entities;
using Restaurant.Products.Entities;
using Restaurant.Products.Services;
using Restaurant.Recipes.Dtos;
using Restaurant.Recipes.Permissions;
using Restaurant.Recipes.Repositories;
using Restaurant.Shared.Data;
using Restaurant.Shared.Organizations;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Linq.Dynamic.Core;
using System.Text.Json;
using System.Threading.Tasks;
using Volo.Abp;
using Volo.Abp.Application.Dtos;
using Volo.Abp.Data;
using Volo.Abp.Domain.Repositories;
using Volo.Abp.Identity;

namespace Restaurant.Recipes.Services
{
    public class RecipeAppService : AppService, IRecipeAppService
    {
        private readonly IRecipeRepository _recipeRepository;
        private readonly RecipeManager _recipeManager;

        // ✅ Cross-module repositories (Application layer'da)
        private readonly IRepository<IngredientDefinition, Guid> _ingredientDefinitionRepository;
        private readonly IRepository<Ingredient, Guid> _ingredientRepository;
        private readonly IRepository<Product, Guid> _productRepository;
        private readonly IRepository<ProductOrganizationUnit, Guid> _productOrganizationUnitRepository;
        private readonly IRepository<OrganizationUnit, Guid> _organizationUnitRepository;
        private readonly ICurrentOrganizationUnit _currentOu;
        private readonly IDataFilter _dataFilter;

        // ✅ Cross-module domain service
        private readonly ProductManager _productManager;

        public RecipeAppService(
            IRecipeRepository recipeRepository,
            IRepository<IngredientDefinition, Guid> ingredientDefinitionRepository,
            IRepository<Ingredient, Guid> ingredientRepository,
            IRepository<Product, Guid> productRepository,
            IRepository<ProductOrganizationUnit, Guid> productOrganizationUnitRepository,
            IRepository<OrganizationUnit, Guid> organizationUnitRepository,
            ICurrentOrganizationUnit currentOu,
            IDataFilter dataFilter,
            RecipeManager recipeManager,
            ProductManager productManager)
        {
            _recipeRepository = recipeRepository;
            _ingredientDefinitionRepository = ingredientDefinitionRepository;
            _ingredientRepository = ingredientRepository;
            _productRepository = productRepository;
            _productOrganizationUnitRepository = productOrganizationUnitRepository;
            _organizationUnitRepository = organizationUnitRepository;
            _currentOu = currentOu;
            _dataFilter = dataFilter;
            _recipeManager = recipeManager;
            _productManager = productManager;
        }

        public async Task<RecipeDto> GetAsync(Guid id)
        {
            var recipe = await _recipeRepository.GetAsync(id);

            return await MapToRecipeDtoWithDetailsAsync(recipe);
        }

        public async Task<PagedResultDto<RecipeDto>> GetListAsync(GetRecipeListDto input)
        {
            var totalCount = await _recipeRepository.GetCountAsync(
                productId: input.ProductId,
                isActive: input.IsActive,
                organizationUnitId: input.OrganizationUnitId,
                filter: input.Filter);

            var recipes = await _recipeRepository.GetListAsync(
                productId: input.ProductId,
                isActive: input.IsActive,
                organizationUnitId: input.OrganizationUnitId,
                filter: input.Filter,
                skipCount: input.SkipCount,
                maxResultCount: input.MaxResultCount);

            // Map to DTO with cross-module data - sayfa başına sabit sayıda toplu sorgu (bkz. REST-75)
            var recipeDtos = await MapToRecipeDtoListWithDetailsAsync(recipes);

            return new PagedResultDto<RecipeDto>(totalCount, recipeDtos);
        }

        [Authorize(Policy = RecipePermissions.Recipes.Create)]
        public async Task<RecipeDto> CreateAsync(CreateRecipeDto input)
        {
            // 1. Product varlığını kontrol et
            var product = await _productRepository.GetAsync(input.ProductId);

            // 1a. Reçete kapsamını belirle: varsayılan olarak o anki (ambient) şubeye özel;
            // birden çok/tüm şubelerde geçerli olması istenirse ayrı bir yetki gerekir.
            var organizationUnitIds = await ResolveOrganizationUnitIdsAsync(input.OrganizationUnitIds);

            // 1b. Kapsamı kesişen (tenant geneli veya ortak bir şube) zaten aktif bir reçete
            // var mı kontrol et - bir ürün için "hangi reçete geçerli" belirsizliğini önler.
            await ValidateRecipeScopeAsync(input.ProductId, organizationUnitIds);

            // 2. ✅ Cross-module: Ingredient TANIMLARINI (tenant geneli) validate et
            var definitionDict = await GetIngredientDefinitionsAsync(
                input.Items.Select(i => i.IngredientId));

            // 3. ✅ Cross-module: birim kodlarını tanım üzerinden validate et
            foreach (var itemDto in input.Items)
            {
                var definition = definitionDict[itemDto.IngredientId];

                var validUnits = definition.GetRecipeUnits().Select(u => u.Code).ToList();

                if (!validUnits.Contains(itemDto.UnitCode))
                {
                    throw new BusinessException(RecipeErrorCodes.InvalidUnit)
                        .WithData("UnitCode", itemDto.UnitCode)
                        .WithData("IngredientName", definition.Name);
                }
            }

            // 4. Recipe entity oluştur
            var recipe = new Recipe(
                GuidGenerator.Create(),
                input.ProductId,
                input.PortionSize,
                input.PortionUnit,
                input.Name,
                organizationUnitIds
            );

            recipe.SetDescription(input.Description);

            // 5. Items ekle
            foreach (var itemDto in input.Items)
            {
                recipe.AddItem(
                    itemDto.IngredientId,
                    itemDto.Quantity,
                    itemDto.UnitCode,
                    itemDto.Notes
                );
            }

            recipe.SetSubRecipes(input.SubrecipeIds ?? new List<Guid>());

            // 6. Domain validation (yalnızca yapısal - stok/maliyet kontrolü YOK, bkz. CalculateCostAsync)
            _recipeManager.ValidateRecipeStructure(recipe);

            // 7. Persist
            await _recipeRepository.InsertAsync(recipe);

            // 8. Map to DTO
            return await MapToRecipeDtoWithDetailsAsync(recipe);
        }

        [Authorize(Policy = RecipePermissions.Recipes.Update)]
        public async Task<RecipeDto> UpdateAsync(Guid id, UpdateRecipeDto input)
        {
            var recipe = await _recipeRepository.GetAsync(id);

            // 1. Temel bilgileri güncelle
            recipe.SetName(input.Name);
            recipe.SetDescription(input.Description);
            recipe.SetPortionSize(input.PortionSize, input.PortionUnit);
            recipe.SetSubRecipes(input.SubrecipeIds ?? new List<Guid>());

            // 2. ✅ Cross-module: Ingredient tanımlarının var olduğunu doğrula
            await GetIngredientDefinitionsAsync(input.Items.Select(i => i.IngredientId));

            // 3. Items'ları yeniden oluştur (basit yöntem: clear + add)
            recipe.ClearItems();

            foreach (var itemDto in input.Items)
            {
                recipe.AddItem(
                    itemDto.IngredientId,
                    itemDto.Quantity,
                    itemDto.UnitCode,
                    itemDto.Notes
                );
            }

            // 4. Domain validation (yalnızca yapısal - stok/maliyet kontrolü YOK, bkz. CalculateCostAsync)
            _recipeManager.ValidateRecipeStructure(recipe);

            // 5. Persist
            await _recipeRepository.UpdateAsync(recipe);

            return await MapToRecipeDtoWithDetailsAsync(recipe);
        }

        [Authorize(Policy = RecipePermissions.Recipes.Delete)]
        public async Task DeleteAsync(Guid id)
        {
            var recipe = await _recipeRepository.GetAsync(id);

            await _recipeRepository.DeleteAsync(recipe);

            // Şubeye özel bir reçete silindiğinde, atandığı şube(ler)in hesaplanan maliyeti artık
            // geçersiz (bayat) kalmasın. Tenant geneli reçete silindiğinde ise hangi şube(ler)in,
            // maliyeti bu reçeteden geldiği izlenmediğinden güvenle temizlenemiyor - bilinen bir
            // sınırlama; gerekirse UpdateProductCostFromRecipeAsync başka bir reçeteyle yeniden
            // senkronize edilmeli.
            if (!recipe.IsTenantWide)
            {
                foreach (var organizationUnitId in recipe.OrganizationUnitIds)
                {
                    await _productManager.ClearProductCostForOrganizationUnitAsync(recipe.ProductId, organizationUnitId);
                }
            }
        }

        [Authorize(Policy = RecipePermissions.Recipes.Activate)]
        public async Task<RecipeDto> ActivateAsync(Guid id)
        {
            var recipe = await _recipeRepository.GetAsync(id);
            recipe.Activate();
            await _recipeRepository.UpdateAsync(recipe);

            return await MapToRecipeDtoWithDetailsAsync(recipe);
        }

        [Authorize(Policy = RecipePermissions.Recipes.Deactivate)]
        public async Task<RecipeDto> DeactivateAsync(Guid id)
        {
            var recipe = await _recipeRepository.GetAsync(id);
            recipe.Deactivate();
            await _recipeRepository.UpdateAsync(recipe);

            return await MapToRecipeDtoWithDetailsAsync(recipe);
        }

        [Authorize(Policy = RecipePermissions.Recipes.CalculateCost)]
        public async Task<RecipeCostDto> CalculateCostAsync(Guid id)
        {
            var recipe = await _recipeRepository.GetAsync(id);

            return await CalculateCostInternalAsync(recipe, targetOrganizationUnitId: null);
        }

        /// <summary>
        /// Reçetenin maliyetini ilgili şube(ler)in ProductOrganizationUnit.Cost alanına yazar.
        /// - Şubeye özel reçete: yalnızca kendi atandığı şube(ler)e senkronize edilir.
        /// - Tenant geneli reçete: stoku uygun olan HER şubede AYRI AYRI hesaplanır ve o şubenin
        ///   kaydına yazılır.
        /// Her iki durumda da stoku eksik/pasif olan şubeler hatasız atlanır (o şube daha sonra
        /// stoklandığında tekrar senkronize edilebilir) - tek bir hedef şubenin eksik stoku,
        /// reçetenin atandığı diğer şubelerin senkronizasyonunu engellememeli.
        /// </summary>
        [Authorize(Policy = RecipePermissions.Recipes.UpdateProductCostFromRecipe)]
        public async Task UpdateProductCostFromRecipeAsync(Guid recipeId)
        {
            var recipe = await _recipeRepository.GetAsync(recipeId);

            var targetOrganizationUnitIds = recipe.IsTenantWide
                ? (await _organizationUnitRepository.GetListAsync()).Select(ou => ou.Id).ToList()
                : recipe.OrganizationUnitIds.ToList();

            foreach (var organizationUnitId in targetOrganizationUnitIds)
            {
                RecipeCostDto costDto;
                try
                {
                    costDto = await CalculateCostInternalAsync(recipe, organizationUnitId);
                }
                catch (BusinessException ex) when (
                    ex.Code == RecipeErrorCodes.IngredientNotStockedInCurrentBranch ||
                    ex.Code == RecipeErrorCodes.InactiveIngredient)
                {
                    continue;
                }

                await _productManager.UpdateProductCostForOrganizationUnitAsync(
                    costDto.ProductId,
                    organizationUnitId,
                    costDto.CostPerPortion,
                    costDto.Currency
                );
            }
        }

        /// <summary>
        /// Reçetenin atandığı şube listesini değiştirir (boş liste = tenant geneli). Bu, Create'teki
        /// ambient-varsayılan yoldan farklı olarak her zaman açık bir kapsam belirleme eylemidir,
        /// bu yüzden her zaman CreateForAllOrganizationUnits yetkisi ister (null/ambient varsayılan
        /// kaçış yolu burada yok).
        /// </summary>
        [Authorize(Policy = RecipePermissions.Recipes.CreateForAllOrganizationUnits)]
        public async Task<RecipeDto> SetOrganizationUnitsAsync(Guid id, List<Guid> organizationUnitIds)
        {
            var recipe = await _recipeRepository.GetAsync(id);

            var distinctIds = (organizationUnitIds ?? new List<Guid>()).Distinct().ToList();

            await ValidateRecipeScopeAsync(recipe.ProductId, distinctIds, excludeRecipeId: id);

            recipe.SetOrganizationUnits(distinctIds);
            await _recipeRepository.UpdateAsync(recipe);

            return await MapToRecipeDtoWithDetailsAsync(recipe);
        }

        /* ========================================
         * PRIVATE HELPERS
         * ======================================== */

        /// <summary>
        /// Reçete kapsamını (scope) belirler. Varsayılan (null): o anki (ambient) tek şube -
        /// client'ın başka bir şube belirtmesine gerek yoktur, sunucu her zaman ambient OU'yu
        /// kullanır, ek yetki gerekmez. Açıkça bir liste verilmişse (boş = tenant geneli, dolu =
        /// belirli şube(ler)) bu, kendi ambient şubenin ötesine geçen bir yetki gerektirir.
        /// </summary>
        private async Task<List<Guid>> ResolveOrganizationUnitIdsAsync(List<Guid>? organizationUnitIds)
        {
            if (organizationUnitIds == null)
            {
                var ambientOrganizationUnitId = OrganizationUnitContextGuard.GetRequiredCurrentOrganizationUnitId(_currentOu);
                return new List<Guid> { ambientOrganizationUnitId };
            }

            await AuthorizationService.CheckAsync(RecipePermissions.Recipes.CreateForAllOrganizationUnits);

            return organizationUnitIds.Distinct().ToList();
        }

        /// <summary>
        /// Verilen şube(ler)in var olduğunu doğrular; ardından kapsamı kesişen (tenant geneli
        /// veya ortak bir şube) zaten aktif bir reçete olup olmadığını kontrol eder - bir ürün
        /// için "hangi reçete geçerli" belirsizliğini önler. Boş liste = tenant geneli, ki bu her
        /// zaman diğer TÜM kapsamlarla çakışır (tenant geneli reçete tüm şubeleri kapsar).
        /// </summary>
        private async Task ValidateRecipeScopeAsync(Guid productId, List<Guid> organizationUnitIds, Guid? excludeRecipeId = null)
        {
            foreach (var organizationUnitId in organizationUnitIds)
            {
                var ouExists = await _organizationUnitRepository.AnyAsync(ou => ou.Id == organizationUnitId);
                if (!ouExists)
                {
                    throw new BusinessException(RecipeErrorCodes.OrganizationUnitNotFound)
                        .WithData("OrganizationUnitId", organizationUnitId);
                }
            }

            var isNewTenantWide = organizationUnitIds.Count == 0;

            var existingActiveRecipes = await _recipeRepository.GetListAsync(productId: productId, isActive: true);

            foreach (var existingRecipe in existingActiveRecipes)
            {
                if (excludeRecipeId.HasValue && existingRecipe.Id == excludeRecipeId.Value)
                {
                    continue;
                }

                // Tenant geneli ile şubeye özel bir reçete AYNI ürün için birlikte var olabilir
                // (bkz. Should_Allow_TenantWide_And_BranchSpecific_Recipe_To_Coexist_For_Same_Product) -
                // çakışma yalnızca aynı "seviyede" ve örtüşen kapsamlar arasında olur: iki tenant
                // geneli reçete, ya da ortak bir şubeyi paylaşan iki şubeye özel reçete.
                bool conflicts;
                if (isNewTenantWide && existingRecipe.IsTenantWide)
                {
                    conflicts = true;
                }
                else if (!isNewTenantWide && !existingRecipe.IsTenantWide)
                {
                    conflicts = organizationUnitIds.Intersect(existingRecipe.OrganizationUnitIds).Any();
                }
                else
                {
                    conflicts = false;
                }

                if (conflicts)
                {
                    throw new BusinessException(RecipeErrorCodes.DuplicateActiveRecipeForScope)
                        .WithData("Scope", isNewTenantWide ? L["TenantWide"] : L["BranchSpecific"]);
                }
            }
        }

        /// <summary>
        /// CalculateCostAsync ve UpdateProductCostFromRecipeAsync'in paylaştığı hesaplama mantığı.
        /// targetOrganizationUnitId null ise (tekil görüntüleme senaryosu) tenant geneli reçetede
        /// ambient/current OU kullanılır; verilirse (senkronizasyon senaryosu) o şube açıkça hedeflenir.
        /// </summary>
        private async Task<RecipeCostDto> CalculateCostInternalAsync(Recipe recipe, Guid? targetOrganizationUnitId)
        {
            // ✅ Cross-module: Ingredient tanımlarını çek
            var ingredientDefinitionIds = _recipeManager.GetRequiredIngredients(recipe).Keys.ToList();
            var definitionDict = await GetIngredientDefinitionsAsync(ingredientDefinitionIds);

            // ✅ Ingredient cost map oluştur (hedef şubenin ya da ambient şubenin stok kaydı üzerinden)
            var ingredientCosts = await BuildIngredientCostMapAsync(recipe, definitionDict, targetOrganizationUnitId);

            // Domain service: Maliyet hesaplama
            var costResult = _recipeManager.CalculateRecipeCost(recipe, ingredientCosts);

            // ✅ Cross-module: Product bilgisini çek
            var product = await _productRepository.GetAsync(recipe.ProductId);

            return new RecipeCostDto
            {
                RecipeId = recipe.Id,
                RecipeName = recipe.Name,
                ProductId = product.Id,
                ProductName = product.Name,
                TotalCost = costResult.TotalCost,
                CostPerPortion = costResult.CostPerPortion,
                Currency = costResult.Currency,
                ItemCosts = costResult.ItemCosts.Select(ic => new RecipeItemCostDto
                {
                    IngredientId = ic.IngredientId,
                    IngredientName = ic.IngredientName,
                    Quantity = ic.Quantity,
                    UnitCode = ic.UnitCode,
                    QuantityInBaseUnit = ic.QuantityInBaseUnit,
                    BaseUnitCode = ic.BaseUnitCode,
                    UnitCost = ic.UnitCost,
                    TotalCost = ic.TotalCost
                }).ToList()
            };
        }

        /// <summary>
        /// ✅ Cross-module: verilen ID'lerin tamamı için IngredientDefinition çeker (tenant geneli,
        /// şube bağlamından bağımsız). Eksik olan varsa Recipe:InvalidIngredients fırlatır.
        /// </summary>
        private async Task<Dictionary<Guid, IngredientDefinition>> GetIngredientDefinitionsAsync(IEnumerable<Guid> ingredientDefinitionIds)
        {
            var ids = ingredientDefinitionIds.Distinct().ToList();
            var definitions = await _ingredientDefinitionRepository.GetListAsync(d => ids.Contains(d.Id));

            if (definitions.Count != ids.Count)
            {
                throw new BusinessException(RecipeErrorCodes.InvalidIngredients);
            }

            return definitions.ToDictionary(d => d.Id);
        }

        /// <summary>
        /// Şubeye özel (tenant geneli olmayan) bir reçete için hangi şubenin stok/maliyet
        /// verisinin kullanılacağını belirler. Sıra: (1) çağıranın verdiği targetOrganizationUnitId
        /// reçetenin kendi atandığı şubelerden biriyse o (senkronizasyon senaryosu, bkz.
        /// UpdateProductCostFromRecipeAsync - çağıran zaten reçetenin şubelerini tek tek geziyor);
        /// (2) o anki (ambient) şube reçetenin atandığı şubelerden biriyse ambient şube
        /// (görüntüleme senaryosu - kullanıcı nerede duruyorsa oradan bakar); (3) hiçbiri
        /// eşleşmezse reçeteye atanmış İLK şube (deterministik varsayılan - örn. tek şubeli bir
        /// reçete başka bir şubeden görüntülenirse hep kendi şubesini gösterir).
        /// Tenant geneli reçetede targetOrganizationUnitId'nin kendisi (verilmişse) ya da
        /// (verilmemişse) ambient bağlam kullanılır - bkz. BuildIngredientCostMapAsync.
        /// </summary>
        private Guid? ResolveEffectiveOrganizationUnitId(Recipe recipe, Guid? targetOrganizationUnitId)
        {
            if (recipe.IsTenantWide)
            {
                return targetOrganizationUnitId;
            }

            if (targetOrganizationUnitId.HasValue && recipe.OrganizationUnitIds.Contains(targetOrganizationUnitId.Value))
            {
                return targetOrganizationUnitId;
            }

            if (_currentOu.Id.HasValue && recipe.OrganizationUnitIds.Contains(_currentOu.Id.Value))
            {
                return _currentOu.Id;
            }

            return recipe.OrganizationUnitIds.First();
        }

        /// <summary>
        /// ✅ Cross-module orchestration: Recipe -> Ingredient cost map.
        /// Hedef şube, şubeye özel reçetelerde ResolveEffectiveOrganizationUnitId ile belirlenir;
        /// tenant geneli reçetede ise hiçbiri yoksa o anki (ambient) OrganizationUnit bağlamı -
        /// IMultiOrganizationUnit global filtresi sayesinde sorgu otomatik daralır (bkz.
        /// OrganizationUnitFilteredDbContext).
        /// İlgili şubede stoklanmayan malzemeler için ham exception yerine anlamlı bir
        /// BusinessException fırlatılır (önceki davranış: KeyNotFoundException/InvalidOperationException).
        /// </summary>
        private async Task<Dictionary<Guid, IngredientCostInfo>> BuildIngredientCostMapAsync(
            Recipe recipe,
            Dictionary<Guid, IngredientDefinition> definitionDict,
            Guid? targetOrganizationUnitId = null)
        {
            var definitionIds = recipe.Items.Select(i => i.IngredientId).Distinct().ToList();

            var effectiveOrganizationUnitId = ResolveEffectiveOrganizationUnitId(recipe, targetOrganizationUnitId);

            List<Ingredient> stockItems;
            if (effectiveOrganizationUnitId.HasValue)
            {
                using (_dataFilter.Disable<IMultiOrganizationUnit>())
                {
                    stockItems = await _ingredientRepository.GetListAsync(
                        i => definitionIds.Contains(i.IngredientDefinitionId) &&
                             i.OrganizationUnitId == effectiveOrganizationUnitId.Value);
                }
            }
            else
            {
                stockItems = await _ingredientRepository.GetListAsync(i => definitionIds.Contains(i.IngredientDefinitionId));
            }

            var stockByDefinitionId = stockItems
                .GroupBy(i => i.IngredientDefinitionId)
                .ToDictionary(g => g.Key, g => g.First());

            var missingIds = definitionIds.Except(stockByDefinitionId.Keys).ToList();
            if (missingIds.Any())
            {
                var missingNames = missingIds.Select(missingId =>
                    definitionDict.TryGetValue(missingId, out var d) ? d.Name : missingId.ToString());

                throw new BusinessException(RecipeErrorCodes.IngredientNotStockedInCurrentBranch)
                    .WithData("Ingredients", string.Join(", ", missingNames));
            }

            var inactiveStock = stockByDefinitionId.Values.FirstOrDefault(s => !s.IsActive);
            if (inactiveStock != null)
            {
                var name = definitionDict.TryGetValue(inactiveStock.IngredientDefinitionId, out var d) ? d.Name : inactiveStock.IngredientDefinitionId.ToString();

                throw new BusinessException(RecipeErrorCodes.InactiveIngredient)
                    .WithData("IngredientName", name);
            }

            var costMap = new Dictionary<Guid, IngredientCostInfo>();

            foreach (var item in recipe.Items)
            {
                var definition = definitionDict[item.IngredientId];
                var stock = stockByDefinitionId[item.IngredientId];

                var conversionFactor = definition.ConvertToBaseUnit(1, item.UnitCode);

                costMap[item.IngredientId] = new IngredientCostInfo
                {
                    IngredientId = definition.Id,
                    IngredientName = definition.Name,
                    BaseUnitCode = definition.BaseUnit.Code,
                    UnitCost = stock.UnitCost,
                    ConversionFactor = conversionFactor,
                    Currency = stock.Currency,
                    WastePercentage = stock.WasteRate
                };
            }

            return costMap;
        }

        /// <summary>
        /// ✅ Cross-module mapping: Recipe entity -> RecipeDto (Product ve Ingredient TANIM verisiyle).
        /// İsim/kod gösterimi tenant geneli IngredientDefinition'dan gelir; bu sayede reçete hangi
        /// şube bağlamından görüntülenirse görüntülensin (maliyet hesaplamanın aksine) her zaman
        /// çözülebilir.
        /// </summary>
        private async Task<RecipeDto> MapToRecipeDtoWithDetailsAsync(Recipe recipe)
        {
            var dtos = await MapToRecipeDtoListWithDetailsAsync(new List<Recipe> { recipe });
            return dtos[0];
        }

        /// <summary>
        /// MapToRecipeDtoWithDetailsAsync'in toplu (batch) hali - REST-75: GetListAsync artık her
        /// reçete için ayrı ayrı Product/Subrecipe/IngredientDefinition/OrganizationUnit/
        /// ProductOrganizationUnit sorgusu atmak yerine, sayfadaki TÜM reçeteler için bu beş
        /// sorguyu tek seferde (id listeleriyle) çalıştırıp sonucu bellekte eşleştiriyor - sayfa
        /// başına sorgu sayısı artık kayıt sayısından bağımsız (sabit).
        /// </summary>
        private async Task<List<RecipeDto>> MapToRecipeDtoListWithDetailsAsync(List<Recipe> recipes)
        {
            if (recipes.Count == 0)
            {
                return new List<RecipeDto>();
            }

            // ✅ Cross-module: Product bilgilerini toplu çek
            var productIds = recipes.Select(r => r.ProductId).Distinct().ToList();
            var products = await _productRepository.GetListAsync(p => productIds.Contains(p.Id));
            var productDict = products.ToDictionary(p => p.Id);

            // Reçetelerde bulunan tüm alt reçete ID'lerini toplu çek
            var recipeSubrecipeIds = recipes.ToDictionary(
                r => r.Id,
                r => JsonSerializer.Deserialize<List<Guid>>(r.Subrecipes) ?? new List<Guid>());

            var allSubrecipeIds = recipeSubrecipeIds.Values.SelectMany(ids => ids).Distinct().ToList();
            var subrecipeDict = allSubrecipeIds.Any()
                ? (await _recipeRepository.GetListAsync(r => allSubrecipeIds.Contains(r.Id))).ToDictionary(r => r.Id)
                : new Dictionary<Guid, Recipe>();

            // ✅ Cross-module: Ingredient tanım bilgilerini toplu çek (tenant geneli)
            var allIngredientDefinitionIds = recipes.SelectMany(r => r.Items.Select(i => i.IngredientId)).Distinct().ToList();
            var definitionDict = allIngredientDefinitionIds.Any()
                ? (await _ingredientDefinitionRepository.GetListAsync(d => allIngredientDefinitionIds.Contains(d.Id))).ToDictionary(d => d.Id)
                : new Dictionary<Guid, IngredientDefinition>();

            // ✅ Cross-module (Identity): şubeye özel reçeteler için şube adlarını toplu çek
            var allOrganizationUnitIds = recipes.Where(r => !r.IsTenantWide).SelectMany(r => r.OrganizationUnitIds).Distinct().ToList();
            var organizationUnitNameById = allOrganizationUnitIds.Any()
                ? (await _organizationUnitRepository.GetListAsync(ou => allOrganizationUnitIds.Contains(ou.Id)))
                    .ToDictionary(ou => ou.Id, ou => ou.DisplayName)
                : new Dictionary<Guid, string>();

            // ✅ Cross-module: gösterilecek maliyet, reçete şubeye özelse ResolveEffectiveOrganizationUnitId
            // ile belirlenen şubeden, tenant geneliyse o anki (ambient) şubenin ProductOrganizationUnit
            // kaydından gelir - artık tek bir paylaşılan Product.Cost yok, her şubenin kendi maliyeti var.
            var effectiveOuByRecipeId = recipes.ToDictionary(
                r => r.Id,
                r => ResolveEffectiveOrganizationUnitId(r, targetOrganizationUnitId: null));

            var costLookupPairs = recipes
                .Where(r => effectiveOuByRecipeId[r.Id].HasValue)
                .Select(r => (ProductId: r.ProductId, OrganizationUnitId: effectiveOuByRecipeId[r.Id]!.Value))
                .Distinct()
                .ToList();

            var costDict = new Dictionary<(Guid ProductId, Guid OrganizationUnitId), ProductOrganizationUnit>();
            if (costLookupPairs.Any())
            {
                var costProductIds = costLookupPairs.Select(p => p.ProductId).Distinct().ToList();
                var costOrganizationUnitIds = costLookupPairs.Select(p => p.OrganizationUnitId).Distinct().ToList();

                using (_dataFilter.Disable<IMultiOrganizationUnit>())
                {
                    var productOrganizationUnits = await _productOrganizationUnitRepository.GetListAsync(
                        x => costProductIds.Contains(x.ProductId) && costOrganizationUnitIds.Contains(x.OrganizationUnitId));

                    costDict = productOrganizationUnits.ToDictionary(x => (x.ProductId, x.OrganizationUnitId));
                }
            }

            var result = new List<RecipeDto>();

            foreach (var recipe in recipes)
            {
                var product = productDict[recipe.ProductId];

                var organizationUnitNames = recipe.IsTenantWide
                    ? new List<string>()
                    : recipe.OrganizationUnitIds
                        .Select(id => organizationUnitNameById.TryGetValue(id, out var name) ? name : id.ToString())
                        .ToList();

                var effectiveOu = effectiveOuByRecipeId[recipe.Id];
                decimal? costPerPortion = null;
                var currency = product.Currency;

                if (effectiveOu.HasValue && costDict.TryGetValue((recipe.ProductId, effectiveOu.Value), out var productOrganizationUnit))
                {
                    costPerPortion = productOrganizationUnit.Cost;
                    if (productOrganizationUnit.Currency != null)
                    {
                        currency = productOrganizationUnit.Currency;
                    }
                }

                var subrecipeItems = recipeSubrecipeIds[recipe.Id]
                    .Where(id => subrecipeDict.ContainsKey(id))
                    .Select(id => subrecipeDict[id])
                    .ToList();

                result.Add(new RecipeDto
                {
                    Id = recipe.Id,
                    ProductId = recipe.ProductId,
                    ProductName = product.Name, // Cross-module data
                    Name = recipe.Name,
                    Description = recipe.Description,
                    PortionSize = recipe.PortionSize,
                    PortionUnit = recipe.PortionUnit,
                    IsActive = recipe.IsActive,
                    OrganizationUnitIds = recipe.OrganizationUnitIds.ToList(),
                    OrganizationUnitNames = organizationUnitNames,
                    CostPerPortion = costPerPortion,
                    Currency = currency,
                    CreationTime = recipe.CreationTime,
                    Items = recipe.Items.Select(item =>
                    {
                        if (!definitionDict.TryGetValue(item.IngredientId, out var definition))
                        {
                            throw new BusinessException(RecipeErrorCodes.IngredientDefinitionNotFound)
                                .WithData("IngredientId", item.IngredientId)
                                .WithData("RecipeItemId", item.Id);
                        }

                        return new RecipeItemDto
                        {
                            Id = item.Id,
                            IngredientId = item.IngredientId,
                            IngredientName = definition.Name, // Cross-module
                            IngredientCode = definition.Code, // Cross-module
                            Quantity = item.Quantity,
                            UnitCode = item.UnitCode,
                            DisplayOrder = item.DisplayOrder,
                            Notes = item.Notes
                        };
                    }).ToList(),
                    Subrecipes = subrecipeItems.Select(sr => new RecipeDto
                    {
                        Id = sr.Id,
                        ProductId = sr.ProductId,
                        Name = sr.Name,
                        Description = sr.Description,
                        PortionSize = sr.PortionSize,
                        PortionUnit = sr.PortionUnit,
                        IsActive = sr.IsActive,
                        CreationTime = sr.CreationTime
                    }).ToList()
                });
            }

            return result;
        }
    }
}
