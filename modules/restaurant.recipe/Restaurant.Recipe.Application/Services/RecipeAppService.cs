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
            // 1. Çıktı Product ise varlığını kontrol et (bkz. REST-202 - artık opsiyonel).
            if (input.OutputProductId.HasValue)
            {
                await _productRepository.GetAsync(input.OutputProductId.Value);
            }

            // 1a. Reçete kapsamını belirle: varsayılan olarak o anki (ambient) şubeye özel;
            // birden çok/tüm şubelerde geçerli olması istenirse ayrı bir yetki gerekir.
            var organizationUnitIds = await ResolveOrganizationUnitIdsAsync(input.OrganizationUnitIds);

            // 1b. Kapsamı kesişen (tenant geneli veya ortak bir şube) zaten aktif bir reçete
            // var mı kontrol et - bir ürün/ara ürün için "hangi reçete geçerli" belirsizliğini önler.
            // Çıktısı olmayan (phantom) reçeteler bu kontrole hiç takılmaz (bkz. ValidateRecipeScopeAsync).
            await ValidateRecipeScopeAsync(input.OutputProductId, input.OutputIngredientDefinitionId, organizationUnitIds);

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

            // 3b. ✅ Alt reçeteler (bkz. REST-174): referans verilen reçetelerin/stoklanan ara
            // ürünlerin var olduğunu doğrula, ardından dairesel referans/aşırı derinlik kontrolü yap.
            var subRecipeInputs = input.SubRecipes ?? new List<CreateRecipeSubRecipeDto>();
            await ValidateSubRecipesAsync(subRecipeInputs);

            var newRecipeId = GuidGenerator.Create();
            await EnsureNoCircularOrExcessiveDepthSubRecipeReferencesAsync(newRecipeId, subRecipeInputs.Select(sr => sr.SubRecipeId));

            // 4. Recipe entity oluştur
            var recipe = new Recipe(
                newRecipeId,
                input.OutputProductId,
                input.PortionSize,
                input.PortionUnit,
                input.Name,
                organizationUnitIds
            );

            recipe.SetDescription(input.Description);

            // 4b. bkz. REST-175: üretimde stoğa gireceği IngredientDefinition (opsiyonel).
            await ValidateAndSetOutputIngredientDefinitionAsync(recipe, input.OutputIngredientDefinitionId);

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

            // 5b. Alt reçeteler ekle
            foreach (var subRecipeDto in subRecipeInputs)
            {
                recipe.AddSubRecipe(
                    subRecipeDto.SubRecipeId,
                    subRecipeDto.Quantity,
                    subRecipeDto.Notes,
                    subRecipeDto.DisplayOrder
                );
            }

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

            // 1b. bkz. REST-175: üretimde stoğa gireceği IngredientDefinition (opsiyonel).
            await ValidateAndSetOutputIngredientDefinitionAsync(recipe, input.OutputIngredientDefinitionId);

            // 2. ✅ Cross-module: Ingredient tanımlarının var olduğunu doğrula
            await GetIngredientDefinitionsAsync(input.Items.Select(i => i.IngredientId));

            // 2b. ✅ Alt reçeteler (bkz. REST-174) - Create ile aynı doğrulama sırası.
            var subRecipeInputs = input.SubRecipes ?? new List<CreateRecipeSubRecipeDto>();
            await ValidateSubRecipesAsync(subRecipeInputs);
            await EnsureNoCircularOrExcessiveDepthSubRecipeReferencesAsync(recipe.Id, subRecipeInputs.Select(sr => sr.SubRecipeId));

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

            // 3b. Alt reçeteleri yeniden oluştur (aynı clear + add deseni)
            recipe.ClearSubRecipes();

            foreach (var subRecipeDto in subRecipeInputs)
            {
                recipe.AddSubRecipe(
                    subRecipeDto.SubRecipeId,
                    subRecipeDto.Quantity,
                    subRecipeDto.Notes,
                    subRecipeDto.DisplayOrder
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

            // bkz. REST-174 madde 2: artık gerçek bir FK var (Restrict) - burada dostane bir ön
            // kontrolle ham SQL constraint hatası yerine anlamlı bir BusinessException veriyoruz.
            var referencingRecipes = await _recipeRepository.GetListBySubRecipeIdAsync(id);
            if (referencingRecipes.Count > 0)
            {
                throw new BusinessException(RecipeErrorCodes.RecipeUsedAsSubRecipe)
                    .WithData("RecipeNames", string.Join(", ", referencingRecipes.Select(r => r.Name)));
            }

            await _recipeRepository.DeleteAsync(recipe);

            // Şubeye özel bir reçete silindiğinde, atandığı şube(ler)in hesaplanan maliyeti artık
            // geçersiz (bayat) kalmasın. Tenant geneli reçete silindiğinde ise hangi şube(ler)in,
            // maliyeti bu reçeteden geldiği izlenmediğinden güvenle temizlenemiyor - bilinen bir
            // sınırlama; gerekirse UpdateProductCostFromRecipeAsync başka bir reçeteyle yeniden
            // senkronize edilmeli.
            // bkz. REST-202: yalnızca çıktısı Product olan reçetelerin ProductOrganizationUnit.Cost
            // kaydı vardır - ara ürün/phantom reçetelerde temizlenecek bir maliyet kaydı yok.
            if (recipe.OutputProductId.HasValue && !recipe.IsTenantWide)
            {
                foreach (var organizationUnitId in recipe.OrganizationUnitIds)
                {
                    await _productManager.ClearProductCostForOrganizationUnitAsync(recipe.OutputProductId.Value, organizationUnitId);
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

            return await CalculateCostDtoAsync(recipe, targetOrganizationUnitId: null);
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

            // bkz. REST-202: maliyet senkronizasyonu yalnızca çıktısı Product olan reçeteler için
            // anlamlıdır - ProductOrganizationUnit.Cost, ara ürün/phantom reçetelerde yok.
            if (!recipe.OutputProductId.HasValue)
            {
                throw new BusinessException(RecipeErrorCodes.RecipeHasNoProductOutput)
                    .WithData("RecipeId", recipe.Id);
            }

            var targetOrganizationUnitIds = recipe.IsTenantWide
                ? (await _organizationUnitRepository.GetListAsync()).Select(ou => ou.Id).ToList()
                : recipe.OrganizationUnitIds.ToList();

            foreach (var organizationUnitId in targetOrganizationUnitIds)
            {
                RecipeCostDto costDto;
                try
                {
                    costDto = await CalculateCostDtoAsync(recipe, organizationUnitId);
                }
                catch (BusinessException ex) when (
                    ex.Code == RecipeErrorCodes.IngredientNotStockedInCurrentBranch ||
                    ex.Code == RecipeErrorCodes.InactiveIngredient)
                {
                    continue;
                }

                await _productManager.UpdateProductCostForOrganizationUnitAsync(
                    costDto.OutputProductId!.Value,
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

            await ValidateRecipeScopeAsync(recipe.OutputProductId, recipe.OutputIngredientDefinitionId, distinctIds, excludeRecipeId: id);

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
        /// veya ortak bir şube) zaten aktif bir reçete olup olmadığını kontrol eder - bir ürün/ara
        /// ürün için "hangi reçete geçerli" belirsizliğini önler. Boş liste = tenant geneli, ki bu
        /// her zaman diğer TÜM kapsamlarla çakışır (tenant geneli reçete tüm şubeleri kapsar).
        /// bkz. REST-202: çıktısı olmayan (phantom) reçeteler bu kontrole hiç takılmaz - onlar
        /// yalnızca SubRecipeId üzerinden açıkça referans verilerek kullanılır, "hangi reçete
        /// geçerli" belirsizliği söz konusu değildir.
        /// </summary>
        private async Task ValidateRecipeScopeAsync(Guid? outputProductId, Guid? outputIngredientDefinitionId, List<Guid> organizationUnitIds, Guid? excludeRecipeId = null)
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

            if (!outputProductId.HasValue && !outputIngredientDefinitionId.HasValue)
            {
                return;
            }

            var isNewTenantWide = organizationUnitIds.Count == 0;

            var existingActiveRecipes = outputProductId.HasValue
                ? await _recipeRepository.GetListAsync(r => r.OutputProductId == outputProductId.Value && r.IsActive)
                : await _recipeRepository.GetListAsync(r => r.OutputIngredientDefinitionId == outputIngredientDefinitionId!.Value && r.IsActive);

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
        /// CalculateCostAsync ve UpdateProductCostFromRecipeAsync'in paylaştığı üst seviye giriş
        /// noktası - özyinelemeli hesaplamayı (bkz. CalculateCostRecursiveAsync) çalıştırıp DTO'ya
        /// eşler. targetOrganizationUnitId null ise (tekil görüntüleme senaryosu) tenant geneli
        /// reçetede ambient/current OU kullanılır; verilirse (senkronizasyon senaryosu) o şube
        /// açıkça hedeflenir - bu, TÜM özyineleme derinliği boyunca AYNI şube olarak kalır.
        /// </summary>
        private async Task<RecipeCostDto> CalculateCostDtoAsync(Recipe recipe, Guid? targetOrganizationUnitId)
        {
            var costResult = await CalculateCostRecursiveAsync(recipe, targetOrganizationUnitId, new HashSet<Guid>(), depth: 0);

            // bkz. REST-202: çıktı türüne göre yalnızca ilgili cross-module veriyi çek.
            string? outputProductName = null;
            if (recipe.OutputProductId.HasValue)
            {
                var product = await _productRepository.GetAsync(recipe.OutputProductId.Value);
                outputProductName = product.Name;
            }

            string? outputIngredientDefinitionName = null;
            if (recipe.OutputIngredientDefinitionId.HasValue)
            {
                var definition = await _ingredientDefinitionRepository.GetAsync(recipe.OutputIngredientDefinitionId.Value);
                outputIngredientDefinitionName = definition.Name;
            }

            return new RecipeCostDto
            {
                RecipeId = recipe.Id,
                RecipeName = recipe.Name,
                OutputProductId = recipe.OutputProductId,
                OutputProductName = outputProductName,
                OutputIngredientDefinitionId = recipe.OutputIngredientDefinitionId,
                OutputIngredientDefinitionName = outputIngredientDefinitionName,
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
                }).ToList(),
                SubRecipeCosts = costResult.SubRecipeCosts.Select(sc => new RecipeSubRecipeCostDto
                {
                    SubRecipeId = sc.SubRecipeId,
                    SubRecipeName = sc.SubRecipeName,
                    IsStockTracked = sc.IsStockTracked,
                    Quantity = sc.Quantity,
                    TotalCost = sc.TotalCost
                }).ToList()
            };
        }

        /// <summary>
        /// REST-174: reçete maliyetini ÖZYİNELEMELİ hesaplar - Items (RecipeManager.CalculateRecipeCost,
        /// değişmedi) + her alt reçetenin katkısı: phantom -> özyinelemeli kendi maliyeti × kullanılan
        /// porsiyon oranı (bkz. RecipeManager.CalculateSubRecipeContribution); stoklanan -> ara
        /// ürünün KENDİ Ingredient.UnitCost'undan, tıpkı bir Item gibi (bkz. RecipeManager.CalculateItemCost).
        ///
        /// ancestorPath (mevcut DFS yolundaki atalar) girişte eklenip ÇIKIŞTA kaldırılır - bu, aynı
        /// alt reçetenin FARKLI dallardan (elmas bağımlılık, döngü DEĞİL) birden fazla kez
        /// ziyaret edilmesine izin verirken, bir düğümün KENDİ atası olmasını (gerçek döngü) yakalar.
        /// Create/Update zaten yapısal olarak bunu engellediğinden (bkz.
        /// EnsureNoCircularOrExcessiveDepthSubRecipeReferencesAsync) burası son bir savunma hattıdır.
        /// </summary>
        private async Task<RecipeCostResult> CalculateCostRecursiveAsync(
            Recipe recipe, Guid? targetOrganizationUnitId, HashSet<Guid> ancestorPath, int depth)
        {
            const int maxDepth = 5;

            if (depth > maxDepth)
            {
                throw new BusinessException(RecipeErrorCodes.SubRecipeDepthExceeded)
                    .WithData("MaxDepth", maxDepth);
            }

            if (!ancestorPath.Add(recipe.Id))
            {
                throw new BusinessException(RecipeErrorCodes.CircularSubRecipeReference)
                    .WithData("RecipeId", recipe.Id);
            }

            try
            {
                // ✅ Cross-module: Ingredient tanımlarını çek
                var ingredientDefinitionIds = _recipeManager.GetRequiredIngredients(recipe).Keys.ToList();
                var definitionDict = await GetIngredientDefinitionsAsync(ingredientDefinitionIds);

                // ✅ Ingredient cost map oluştur (hedef şubenin ya da ambient şubenin stok kaydı üzerinden)
                var ingredientCosts = await BuildIngredientCostMapAsync(recipe, definitionDict, targetOrganizationUnitId);

                // Domain service: Items maliyeti (değişmedi)
                var itemsResult = _recipeManager.CalculateRecipeCost(recipe, ingredientCosts);

                var subRecipeCosts = new List<RecipeSubRecipeCost>();
                decimal subRecipesCost = 0;

                foreach (var link in recipe.SubRecipes)
                {
                    // bkz. REST-202: phantom/stoklanan ayrımı artık linkte değil, referans verilen
                    // reçetenin KENDİ OutputIngredientDefinitionId'sinde - tek doğruluk kaynağı.
                    var subRecipe = await _recipeRepository.GetAsync(link.SubRecipeId);

                    if (subRecipe.OutputIngredientDefinitionId.HasValue)
                    {
                        // Stoklanan: ara ürün tıpkı bir RecipeItem gibi maliyetlenir - kendi
                        // Ingredient.UnitCost'undan (bkz. RecipeManager.CalculateItemCost). Toplu
                        // Items costMap'ine BİLEREK karıştırılmıyor - aynı IngredientDefinitionId
                        // farklı bir UnitCode ile (bir Item'da VE burada) kullanılabilir, tek bir
                        // paylaşılan ConversionFactor bu durumda yanlış olurdu. Birim, alt reçetenin
                        // KENDİ PortionUnit'idir (kayıt sırasında GetRecipeUnits() ile doğrulanmıştır).
                        var costInfo = await BuildSingleIngredientCostInfoAsync(
                            subRecipe.OutputIngredientDefinitionId.Value, subRecipe.PortionUnit, targetOrganizationUnitId, recipe);

                        var itemCost = _recipeManager.CalculateItemCost(
                            subRecipe.OutputIngredientDefinitionId.Value, link.Quantity, subRecipe.PortionUnit, costInfo);

                        subRecipesCost += itemCost.TotalCost;

                        subRecipeCosts.Add(new RecipeSubRecipeCost
                        {
                            SubRecipeId = link.SubRecipeId,
                            SubRecipeName = subRecipe.Name,
                            IsStockTracked = true,
                            Quantity = link.Quantity,
                            TotalCost = itemCost.TotalCost
                        });
                    }
                    else
                    {
                        // Phantom: alt reçetenin KENDİ maliyeti özyinelemeli hesaplanır, sonra
                        // porsiyon oranıyla üst reçeteye katkısı bulunur.
                        var subResult = await CalculateCostRecursiveAsync(subRecipe, targetOrganizationUnitId, ancestorPath, depth + 1);
                        var contribution = _recipeManager.CalculateSubRecipeContribution(link.Quantity, subResult.CostPerPortion);

                        subRecipesCost += contribution;

                        subRecipeCosts.Add(new RecipeSubRecipeCost
                        {
                            SubRecipeId = link.SubRecipeId,
                            SubRecipeName = subRecipe.Name,
                            IsStockTracked = false,
                            Quantity = link.Quantity,
                            TotalCost = contribution
                        });
                    }
                }

                var combinedTotal = itemsResult.TotalCost + subRecipesCost;

                return new RecipeCostResult
                {
                    TotalCost = combinedTotal,
                    CostPerPortion = combinedTotal / recipe.PortionSize,
                    Currency = itemsResult.Currency,
                    ItemCosts = itemsResult.ItemCosts,
                    SubRecipeCosts = subRecipeCosts
                };
            }
            finally
            {
                ancestorPath.Remove(recipe.Id);
            }
        }

        /// <summary>
        /// Stoklanan tek bir alt reçete satırı için ingredient maliyet bilgisi - bkz.
        /// BuildIngredientCostMapAsync'in Items için yaptığının TEKİL (batch olmayan) hali.
        /// Alt reçete sayısı tipik olarak Items'tan çok daha az olduğundan N+1 burada kabul
        /// edilebilir bir basitlik.
        /// </summary>
        private async Task<IngredientCostInfo> BuildSingleIngredientCostInfoAsync(
            Guid ingredientDefinitionId, string unitCode, Guid? targetOrganizationUnitId, Recipe recipe)
        {
            var definitionDict = await GetIngredientDefinitionsAsync(new[] { ingredientDefinitionId });
            var definition = definitionDict[ingredientDefinitionId];

            var effectiveOrganizationUnitId = ResolveEffectiveOrganizationUnitId(recipe, targetOrganizationUnitId);

            Ingredient? stock;
            if (effectiveOrganizationUnitId.HasValue)
            {
                using (_dataFilter.Disable<IMultiOrganizationUnit>())
                {
                    stock = await _ingredientRepository.FirstOrDefaultAsync(
                        i => i.IngredientDefinitionId == ingredientDefinitionId && i.OrganizationUnitId == effectiveOrganizationUnitId.Value);
                }
            }
            else
            {
                stock = await _ingredientRepository.FirstOrDefaultAsync(i => i.IngredientDefinitionId == ingredientDefinitionId);
            }

            if (stock == null)
            {
                throw new BusinessException(RecipeErrorCodes.IngredientNotStockedInCurrentBranch)
                    .WithData("Ingredients", definition.Name);
            }

            if (!stock.IsActive)
            {
                throw new BusinessException(RecipeErrorCodes.InactiveIngredient)
                    .WithData("IngredientName", definition.Name);
            }

            return new IngredientCostInfo
            {
                IngredientId = definition.Id,
                IngredientName = definition.Name,
                BaseUnitCode = definition.BaseUnit.Code,
                UnitCost = stock.UnitCost,
                ConversionFactor = definition.ConvertToBaseUnit(1, unitCode),
                Currency = stock.Currency,
                WastePercentage = stock.WasteRate
            };
        }

        /// <summary>
        /// REST-174 madde 3: Create/Update sırasında dairesel referans (A -&gt; B -&gt; A) ve aşırı
        /// derinliği yapısal olarak reddeder - BFS ile "recipeId'ye geri dönülebiliyor mu" ve
        /// "azami derinlik aşıldı mı" kontrol edilir. Aynı düğüme birden fazla yoldan ulaşmak
        /// (elmas bağımlılık - iki farklı alt reçete AYNI ortak alt reçeteyi kullanıyor) döngü
        /// DEĞİLDİR; global visited set bunu güvenle bir kez işleyip atlar.
        /// </summary>
        private async Task EnsureNoCircularOrExcessiveDepthSubRecipeReferencesAsync(Guid recipeId, IEnumerable<Guid> directSubRecipeIds)
        {
            const int maxDepth = 5;

            var queue = new Queue<(Guid Id, int Depth)>(directSubRecipeIds.Distinct().Select(id => (id, 1)));
            var visited = new HashSet<Guid>();

            while (queue.Count > 0)
            {
                var (currentId, depth) = queue.Dequeue();

                if (currentId == recipeId)
                {
                    throw new BusinessException(RecipeErrorCodes.CircularSubRecipeReference)
                        .WithData("RecipeId", recipeId);
                }

                if (depth > maxDepth)
                {
                    throw new BusinessException(RecipeErrorCodes.SubRecipeDepthExceeded)
                        .WithData("MaxDepth", maxDepth);
                }

                if (!visited.Add(currentId))
                {
                    continue;
                }

                var current = await _recipeRepository.GetAsync(currentId);
                foreach (var nested in current.SubRecipes)
                {
                    queue.Enqueue((nested.SubRecipeId, depth + 1));
                }
            }
        }

        /// <summary>
        /// Alt reçete girdilerini doğrular (bkz. REST-174): referans verilen SubRecipeId'lerin
        /// gerçek birer Recipe olduğunu kontrol eder. bkz. REST-202: phantom/stoklanan ayrımı ve
        /// ilgili IngredientDefinition/birim artık burada girdi olarak alınmıyor - alt reçetenin
        /// KENDİ OutputIngredientDefinitionId'sinden türetiliyor, bu yüzden ayrı bir tutarlılık
        /// kontrolüne (eski SubRecipeMissingOutputIngredientDefinition/Mismatch) gerek kalmadı.
        /// </summary>
        private async Task ValidateSubRecipesAsync(List<CreateRecipeSubRecipeDto> subRecipeInputs)
        {
            if (subRecipeInputs.Count == 0)
            {
                return;
            }

            var subRecipeIds = subRecipeInputs.Select(sr => sr.SubRecipeId).Distinct().ToList();
            var existingSubRecipes = await _recipeRepository.GetListAsync(r => subRecipeIds.Contains(r.Id));

            var missingSubRecipeIds = subRecipeIds.Except(existingSubRecipes.Select(r => r.Id)).ToList();
            if (missingSubRecipeIds.Any())
            {
                throw new BusinessException(RecipeErrorCodes.SubRecipeNotFound)
                    .WithData("SubRecipeIds", string.Join(", ", missingSubRecipeIds));
            }
        }

        /// <summary>
        /// bkz. REST-175: Recipe.OutputIngredientDefinitionId'yi doğrulayıp ayarlar - null ise
        /// doğrudan temizler (bu reçete artık üretime/stoklanan alt reçete kullanımına konu
        /// olamaz). Doluysa tanımın var olduğunu ve reçetenin PortionUnit'inin bu tanım için
        /// geçerli bir birim olduğunu (Items/SubRecipe UnitCode doğrulamasıyla AYNI GetRecipeUnits()
        /// kaynağı) kontrol eder.
        /// </summary>
        private async Task ValidateAndSetOutputIngredientDefinitionAsync(Recipe recipe, Guid? outputIngredientDefinitionId)
        {
            if (!outputIngredientDefinitionId.HasValue)
            {
                recipe.SetOutputIngredientDefinition(null);
                return;
            }

            var definition = await _ingredientDefinitionRepository.FindAsync(outputIngredientDefinitionId.Value);
            if (definition == null)
            {
                throw new BusinessException(RecipeErrorCodes.OutputIngredientDefinitionNotFound)
                    .WithData("IngredientDefinitionId", outputIngredientDefinitionId.Value);
            }

            var validUnits = definition.GetRecipeUnits().Select(u => u.Code).ToList();
            if (!validUnits.Contains(recipe.PortionUnit))
            {
                throw new BusinessException(RecipeErrorCodes.OutputUnitIncompatible)
                    .WithData("PortionUnit", recipe.PortionUnit)
                    .WithData("IngredientName", definition.Name);
            }

            recipe.SetOutputIngredientDefinition(outputIngredientDefinitionId.Value);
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

            // ✅ Cross-module: Product bilgilerini toplu çek (bkz. REST-202 - yalnızca çıktısı Product olan reçeteler için)
            var productIds = recipes.Where(r => r.OutputProductId.HasValue).Select(r => r.OutputProductId!.Value).Distinct().ToList();
            var productDict = productIds.Any()
                ? (await _productRepository.GetListAsync(p => productIds.Contains(p.Id))).ToDictionary(p => p.Id)
                : new Dictionary<Guid, Product>();

            // Reçetelerde bulunan tüm alt reçete bağlantılarının işaret ettiği Recipe'leri toplu çek
            // (bkz. REST-174 - artık JSON deserialize değil, gerçek bir owned koleksiyon).
            var allSubrecipeIds = recipes.SelectMany(r => r.SubRecipes.Select(sr => sr.SubRecipeId)).Distinct().ToList();
            var subrecipeDict = allSubrecipeIds.Any()
                ? (await _recipeRepository.GetListAsync(r => allSubrecipeIds.Contains(r.Id))).ToDictionary(r => r.Id)
                : new Dictionary<Guid, Recipe>();

            // ✅ Cross-module: Ingredient tanım bilgilerini toplu çek (tenant geneli) - Items VE
            // stoklanan alt reçetelerin ara ürün tanımları (isim gösterimi için) birlikte. bkz.
            // REST-202: stoklanan olup olmadığı artık subrecipeDict üzerinden türetiliyor.
            var allIngredientDefinitionIds = recipes
                .SelectMany(r => r.Items.Select(i => i.IngredientId))
                .Concat(recipes
                    .SelectMany(r => r.SubRecipes)
                    .Select(sr => subrecipeDict.TryGetValue(sr.SubRecipeId, out var sub) ? sub.OutputIngredientDefinitionId : null)
                    .Where(id => id.HasValue)
                    .Select(id => id!.Value))
                .Concat(recipes.Where(r => r.OutputIngredientDefinitionId.HasValue).Select(r => r.OutputIngredientDefinitionId!.Value))
                .Distinct()
                .ToList();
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

            // bkz. REST-202: ProductOrganizationUnit.Cost kaydı yalnızca çıktısı Product olan reçetelerde vardır.
            var costLookupPairs = recipes
                .Where(r => r.OutputProductId.HasValue && effectiveOuByRecipeId[r.Id].HasValue)
                .Select(r => (ProductId: r.OutputProductId!.Value, OrganizationUnitId: effectiveOuByRecipeId[r.Id]!.Value))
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
                var product = recipe.OutputProductId.HasValue && productDict.TryGetValue(recipe.OutputProductId.Value, out var p) ? p : null;

                var organizationUnitNames = recipe.IsTenantWide
                    ? new List<string>()
                    : recipe.OrganizationUnitIds
                        .Select(id => organizationUnitNameById.TryGetValue(id, out var name) ? name : id.ToString())
                        .ToList();

                var effectiveOu = effectiveOuByRecipeId[recipe.Id];
                decimal? costPerPortion = null;
                var currency = product?.Currency;

                if (product != null && effectiveOu.HasValue && costDict.TryGetValue((product.Id, effectiveOu.Value), out var productOrganizationUnit))
                {
                    costPerPortion = productOrganizationUnit.Cost;
                    if (productOrganizationUnit.Currency != null)
                    {
                        currency = productOrganizationUnit.Currency;
                    }
                }

                result.Add(new RecipeDto
                {
                    Id = recipe.Id,
                    OutputProductId = recipe.OutputProductId,
                    OutputProductName = product?.Name, // Cross-module data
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
                    OutputIngredientDefinitionId = recipe.OutputIngredientDefinitionId,
                    OutputIngredientDefinitionName = recipe.OutputIngredientDefinitionId.HasValue &&
                        definitionDict.TryGetValue(recipe.OutputIngredientDefinitionId.Value, out var outputDefinition)
                            ? outputDefinition.Name
                            : null,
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
                    SubRecipes = recipe.SubRecipes.Select(sr =>
                    {
                        // bkz. REST-202: IsStockTracked/IngredientDefinitionId artık linkte tutulmuyor,
                        // referans verilen alt reçetenin KENDİ OutputIngredientDefinitionId'sinden türetiliyor.
                        subrecipeDict.TryGetValue(sr.SubRecipeId, out var subRecipe);
                        var subOutputIngredientDefinitionId = subRecipe?.OutputIngredientDefinitionId;

                        var subRecipeDto = new RecipeSubRecipeDto
                        {
                            Id = sr.Id,
                            SubRecipeId = sr.SubRecipeId,
                            IsStockTracked = subOutputIngredientDefinitionId.HasValue,
                            IngredientDefinitionId = subOutputIngredientDefinitionId,
                            Quantity = sr.Quantity,
                            DisplayOrder = sr.DisplayOrder,
                            Notes = sr.Notes
                        };

                        if (subRecipe != null)
                        {
                            subRecipeDto.SubRecipeName = subRecipe.Name;
                            subRecipeDto.SubRecipePortionSize = subRecipe.PortionSize;
                            subRecipeDto.SubRecipePortionUnit = subRecipe.PortionUnit;
                        }

                        if (subOutputIngredientDefinitionId.HasValue &&
                            definitionDict.TryGetValue(subOutputIngredientDefinitionId.Value, out var ingredientDefinition))
                        {
                            subRecipeDto.IngredientDefinitionName = ingredientDefinition.Name;
                        }

                        return subRecipeDto;
                    }).ToList()
                });
            }

            return result;
        }
    }
}
