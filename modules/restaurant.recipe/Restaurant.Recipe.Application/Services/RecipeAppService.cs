using Microsoft.AspNetCore.Authorization;
using Restaurant.Inventory;
using Restaurant.Inventory.Entities;
using Restaurant.Products.Entities;
using Restaurant.Products.Services;
using Restaurant.Recipes.BackgroundJobs;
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
using Volo.Abp.BackgroundJobs;
using Volo.Abp.Data;
using Volo.Abp.Domain.Repositories;
using Volo.Abp.Identity;

namespace Restaurant.Recipes.Services
{
    public class RecipeAppService : AppService, IRecipeAppService
    {
        private readonly IRecipeRepository _recipeRepository;
        private readonly IRecipeVersionRepository _recipeVersionRepository;
        private readonly RecipeManager _recipeManager;

        // ✅ Cross-module repositories (Application layer'da)
        private readonly IRepository<IngredientDefinition, Guid> _ingredientDefinitionRepository;
        private readonly IRepository<Ingredient, Guid> _ingredientRepository;
        private readonly IRepository<Product, Guid> _productRepository;
        private readonly IRepository<ProductVariant, Guid> _productVariantRepository;
        private readonly IRepository<ProductOrganizationUnit, Guid> _productOrganizationUnitRepository;
        private readonly IRepository<OrganizationUnit, Guid> _organizationUnitRepository;
        private readonly ICurrentOrganizationUnit _currentOu;
        private readonly IDataFilter _dataFilter;
        private readonly IBackgroundJobManager _backgroundJobManager;

        // ✅ Cross-module domain service
        private readonly ProductManager _productManager;

        public RecipeAppService(
            IRecipeRepository recipeRepository,
            IRecipeVersionRepository recipeVersionRepository,
            IRepository<IngredientDefinition, Guid> ingredientDefinitionRepository,
            IRepository<Ingredient, Guid> ingredientRepository,
            IRepository<Product, Guid> productRepository,
            IRepository<ProductVariant, Guid> productVariantRepository,
            IRepository<ProductOrganizationUnit, Guid> productOrganizationUnitRepository,
            IRepository<OrganizationUnit, Guid> organizationUnitRepository,
            ICurrentOrganizationUnit currentOu,
            IDataFilter dataFilter,
            IBackgroundJobManager backgroundJobManager,
            RecipeManager recipeManager,
            ProductManager productManager)
        {
            _recipeRepository = recipeRepository;
            _recipeVersionRepository = recipeVersionRepository;
            _ingredientDefinitionRepository = ingredientDefinitionRepository;
            _ingredientRepository = ingredientRepository;
            _productRepository = productRepository;
            _productVariantRepository = productVariantRepository;
            _productOrganizationUnitRepository = productOrganizationUnitRepository;
            _organizationUnitRepository = organizationUnitRepository;
            _currentOu = currentOu;
            _dataFilter = dataFilter;
            _backgroundJobManager = backgroundJobManager;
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
            // Reçete aggregate'i IMultiOrganizationUnit ile filtrelenmediğinden, OU parametresi
            // verilmezse repository tüm tenant reçetelerini döndürür. Listeleme her zaman aktif
            // şube kapsamında yapılır; farklı bir şube için istek açıkça OrganizationUnitId ile
            // gönderilmelidir.
            var organizationUnitId = input.OrganizationUnitId
                ?? OrganizationUnitContextGuard.GetRequiredCurrentOrganizationUnitId(_currentOu);

            var totalCount = await _recipeRepository.GetCountAsync(
                productVariantId: input.ProductVariantId,
                isActive: input.IsActive,
                organizationUnitId: organizationUnitId,
                filter: input.Filter);

            var recipes = await _recipeRepository.GetListAsync(
                productVariantId: input.ProductVariantId,
                isActive: input.IsActive,
                organizationUnitId: organizationUnitId,
                filter: input.Filter,
                skipCount: input.SkipCount,
                maxResultCount: input.MaxResultCount);

            // Map to DTO with cross-module data - sayfa başına sabit sayıda toplu sorgu (bkz. REST-75)
            var recipeDtos = await MapToRecipeDtoListWithDetailsAsync(recipes, organizationUnitId);

            return new PagedResultDto<RecipeDto>(totalCount, recipeDtos);
        }

        [Authorize(Policy = RecipePermissions.Recipes.Create)]
        public async Task<RecipeDto> CreateAsync(CreateRecipeDto input)
        {
            // 1. Çıktı ProductVariant ise varlığını kontrol et (bkz. REST-202 - artık opsiyonel; REST-203 - artık Product değil ProductVariant).
            if (input.OutputProductVariantId.HasValue)
            {
                await _productVariantRepository.GetAsync(input.OutputProductVariantId.Value);
            }

            // 1a. Reçete kapsamını belirle: varsayılan olarak o anki (ambient) şubeye özel;
            // birden çok/tüm şubelerde geçerli olması istenirse ayrı bir yetki gerekir.
            var organizationUnitIds = await ResolveOrganizationUnitIdsAsync(input.OrganizationUnitIds);

            // 1b. Kapsamı kesişen (tenant geneli veya ortak bir şube) zaten aktif bir reçete
            // var mı kontrol et - bir ürün/ara ürün için "hangi reçete geçerli" belirsizliğini önler.
            // Çıktısı olmayan (phantom) reçeteler bu kontrole hiç takılmaz (bkz. ValidateRecipeScopeAsync).
            await ValidateRecipeScopeAsync(input.OutputProductVariantId, input.OutputIngredientDefinitionId, organizationUnitIds);

            // 2. ✅ Cross-module: Ingredient TANIMLARINI (tenant geneli) validate et
            var definitionDict = await GetIngredientDefinitionsAsync(
                input.Items.Select(i => i.IngredientDefinitionId));

            // 3. ✅ Cross-module: birim kodlarını tanım üzerinden validate et
            foreach (var itemDto in input.Items)
            {
                var definition = definitionDict[itemDto.IngredientDefinitionId];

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
                input.OutputProductVariantId,
                input.PortionSize,
                input.PortionUnit,
                input.Name,
                organizationUnitIds,
                createdAt: Clock.Now
            );

            recipe.SetDescription(input.Description);

            // 4b. bkz. REST-175: üretimde stoğa gireceği IngredientDefinition (opsiyonel).
            await ValidateAndSetOutputIngredientDefinitionAsync(recipe, input.OutputIngredientDefinitionId);

            // 5. Items ekle
            foreach (var itemDto in input.Items)
            {
                recipe.AddItem(
                    itemDto.IngredientDefinitionId,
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

            // bkz. REST-179 - yeni reçetenin (kendisi üretim reçetesiyse) ve olası üst
            // reçetelerin (kendisi henüz kimse tarafından alt reçete olarak kullanılamayacağından
            // pratikte yalnızca kendisi) alerjen/nutrisyon bilgisi asenkron hesaplanır.
            await _backgroundJobManager.EnqueueAsync<RecalculateIngredientAllergenInfoJobArgs>(
                new RecalculateIngredientAllergenInfoJobArgs { RecipeIds = new List<Guid> { recipe.Id } });

            // 8. Map to DTO
            return await MapToRecipeDtoWithDetailsAsync(recipe);
        }

        [Authorize(Policy = RecipePermissions.Recipes.Update)]
        public async Task<RecipeDto> UpdateAsync(Guid id, UpdateRecipeDto input)
        {
            var recipe = await _recipeRepository.GetAsync(id);

            // bkz. REST-177: versiyonlanacak alanların ESKİ halini, aşağıdaki hiçbir mutasyondan
            // ÖNCE yakala (Items/SubRecipes listelerinin KOPYASI - ClearItems() orijinal listeyi
            // temizler, referans değil kopya tutmazsak eski hali kaybederiz).
            var oldPortionSize = recipe.PortionSize;
            var oldPortionUnit = recipe.PortionUnit;
            var oldOutputIngredientDefinitionId = recipe.OutputIngredientDefinitionId;
            var oldItems = recipe.Items.ToList();
            var oldSubRecipes = recipe.SubRecipes.ToList();

            // 1. Temel bilgileri güncelle (Name/Description BİLEREK versiyonlanmıyor - bkz. kabul kriteri)
            recipe.SetName(input.Name);
            recipe.SetDescription(input.Description);
            recipe.SetPortionSize(input.PortionSize, input.PortionUnit);

            // 1b. bkz. REST-175: üretimde stoğa gireceği IngredientDefinition (opsiyonel).
            await ValidateAndSetOutputIngredientDefinitionAsync(recipe, input.OutputIngredientDefinitionId);

            // 2. ✅ Cross-module: Ingredient tanımlarının var olduğunu doğrula
            await GetIngredientDefinitionsAsync(input.Items.Select(i => i.IngredientDefinitionId));

            // 2b. ✅ Alt reçeteler (bkz. REST-174) - Create ile aynı doğrulama sırası.
            var subRecipeInputs = input.SubRecipes ?? new List<CreateRecipeSubRecipeDto>();
            await ValidateSubRecipesAsync(subRecipeInputs);
            await EnsureNoCircularOrExcessiveDepthSubRecipeReferencesAsync(recipe.Id, subRecipeInputs.Select(sr => sr.SubRecipeId));

            // bkz. REST-177: yapısal (Items/SubRecipes/PortionSize/PortionUnit/
            // OutputIngredientDefinitionId) bir değişiklik VARSA, ESKİ hal kapanan bir
            // RecipeVersion'a donar ve canlı versiyon numarası ilerletilir - yalnızca Name/
            // Description değiştiyse hiçbir versiyon satırı yazılmaz (kabul kriteri).
            var hasVersionableChanges = HasVersionableChanges(
                oldPortionSize, oldPortionUnit, oldOutputIngredientDefinitionId, oldItems, oldSubRecipes,
                recipe.PortionSize, recipe.PortionUnit, recipe.OutputIngredientDefinitionId, input.Items, subRecipeInputs);

            if (hasVersionableChanges)
            {
                var closedAt = Clock.Now;

                var version = new RecipeVersion(
                    GuidGenerator.Create(),
                    recipe.Id,
                    recipe.CurrentVersionNumber,
                    recipe.CurrentVersionValidFrom,
                    closedAt,
                    oldPortionSize,
                    oldPortionUnit,
                    oldOutputIngredientDefinitionId,
                    oldItems,
                    oldSubRecipes);

                await _recipeVersionRepository.InsertAsync(version, autoSave: true);
                recipe.AdvanceVersion(closedAt);
            }

            // 3. Items'ları yeniden oluştur (basit yöntem: clear + add)
            recipe.ClearItems();

            foreach (var itemDto in input.Items)
            {
                recipe.AddItem(
                    itemDto.IngredientDefinitionId,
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

            // bkz. REST-179 - reçete yapısı (Items/SubRecipes/OutputIngredientDefinitionId)
            // GERÇEKTEN değiştiyse (RecipeVersion'ı tetikleyen AYNI sinyal), kendisinin ve olası
            // üst reçetelerin alerjen/nutrisyon bilgisi asenkron yeniden hesaplanır.
            if (hasVersionableChanges)
            {
                await _backgroundJobManager.EnqueueAsync<RecalculateIngredientAllergenInfoJobArgs>(
                    new RecalculateIngredientAllergenInfoJobArgs { RecipeIds = new List<Guid> { recipe.Id } });
            }

            return await MapToRecipeDtoWithDetailsAsync(recipe);
        }

        /// <summary>
        /// bkz. REST-177 - ESKİ (donmuş kopya) hal ile YENİ girdi arasında versiyon gerektiren bir
        /// fark var mı? DisplayOrder kozmetik olduğundan KARŞILAŞTIRMAYA DAHİL EDİLMEZ (yalnızca
        /// sıralama değişse versiyon üretilmez). Name/Description zaten bu metoda hiç girmiyor.
        /// </summary>
        private static bool HasVersionableChanges(
            decimal oldPortionSize, string oldPortionUnit, Guid? oldOutputIngredientDefinitionId,
            List<RecipeItem> oldItems, List<RecipeSubRecipe> oldSubRecipes,
            decimal newPortionSize, string newPortionUnit, Guid? newOutputIngredientDefinitionId,
            List<CreateRecipeItemDto> newItems, List<CreateRecipeSubRecipeDto> newSubRecipes)
        {
            if (oldPortionSize != newPortionSize ||
                oldPortionUnit != newPortionUnit ||
                oldOutputIngredientDefinitionId != newOutputIngredientDefinitionId)
            {
                return true;
            }

            var oldItemSet = oldItems
                .Select(i => (i.IngredientDefinitionId, i.Quantity, i.UnitCode, Notes: i.Notes ?? string.Empty))
                .ToHashSet();
            var newItemSet = newItems
                .Select(i => (i.IngredientDefinitionId, i.Quantity, i.UnitCode, Notes: i.Notes ?? string.Empty))
                .ToHashSet();

            if (!oldItemSet.SetEquals(newItemSet))
            {
                return true;
            }

            var oldSubRecipeSet = oldSubRecipes
                .Select(sr => (sr.SubRecipeId, sr.Quantity, Notes: sr.Notes ?? string.Empty))
                .ToHashSet();
            var newSubRecipeSet = newSubRecipes
                .Select(sr => (sr.SubRecipeId, sr.Quantity, Notes: sr.Notes ?? string.Empty))
                .ToHashSet();

            return !oldSubRecipeSet.SetEquals(newSubRecipeSet);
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

            // bkz. REST-178: maliyetin hangi reçeteden geldiği artık izlendiğinden (SourceRecipeId),
            // tenant geneli/şubeye özel ayrımı yapmaya gerek yok - bu reçeteden GERÇEKTEN maliyet
            // almış TÜM şubeler (kaç şube olursa olsun) doğru şekilde temizlenir. bkz. REST-202:
            // yalnızca çıktısı Product olan reçetelerin ProductOrganizationUnit.Cost kaydı vardır.
            if (recipe.OutputProductVariantId.HasValue)
            {
                await _productManager.ClearProductCostBySourceRecipeIdAsync(recipe.Id);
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
            await UpdateProductCostFromRecipeInternalAsync(recipeId);
        }

        /// <summary>
        /// bkz. REST-178 - `UpdateProductCostFromRecipeAsync`'in yetkilendirmesiz (attribute'suz) hali:
        /// `RecalculateRecipeCostsJob` background job'ı kullanıcı/izin bağlamı olmadan çalıştığından
        /// `[Authorize]` işaretli genel metodu ÇAĞIRAMAZ (AuthorizationInterceptor reddeder) - bu
        /// yüzden asıl mantık buraya taşındı, genel metod ince bir sarmalayıcı haline geldi.
        /// `internal` - yalnızca aynı derlemedeki (Restaurant.Recipe.Application) job tarafından
        /// doğrudan çağrılır, HTTP üzerinden asla erişilemez.
        /// </summary>
        internal async Task UpdateProductCostFromRecipeInternalAsync(Guid recipeId)
        {
            var recipe = await _recipeRepository.GetAsync(recipeId);

            // bkz. REST-202/203: maliyet senkronizasyonu yalnızca çıktısı ProductVariant olan
            // reçeteler için anlamlıdır - ProductOrganizationUnit.Cost, ara ürün/phantom reçetelerde yok.
            if (!recipe.OutputProductVariantId.HasValue)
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

                // bkz. REST-178 - maliyet kaynağı izleme: hangi reçete/versiyon bu maliyeti yazdı.
                await _productManager.UpdateProductCostForOrganizationUnitAsync(
                    costDto.OutputProductVariantId!.Value,
                    organizationUnitId,
                    costDto.CostPerPortion,
                    costDto.Currency,
                    recipe.Id,
                    recipe.CurrentVersionNumber
                );
            }
        }

        /// <summary>
        /// bkz. REST-179 - `RecalculateIngredientAllergenInfoJob` tarafından çağrılır (aynı
        /// internal-çünkü-job-user-context'siz gerekçesi, bkz. UpdateProductCostFromRecipeInternalAsync).
        /// Yalnızca çıktısı bir IngredientDefinition olan (üretim) reçeteler için anlamlıdır -
        /// o tanımın KENDİ AllergenTags/nutrisyon alanlarını bu reçeteden türetilerek yazar.
        /// </summary>
        internal async Task RecomputeIngredientAllergenInfoInternalAsync(Guid recipeId)
        {
            var recipe = await _recipeRepository.GetAsync(recipeId);

            if (!recipe.OutputIngredientDefinitionId.HasValue)
            {
                // Savunma amaçlı - job'ın BFS'i zaten yalnızca bu koşulu sağlayan reçeteleri toplar.
                return;
            }

            var derived = await DeriveAllergenInfoRecursiveAsync(recipe, new HashSet<Guid>(), depth: 0);

            var targetDefinition = await _ingredientDefinitionRepository.GetAsync(recipe.OutputIngredientDefinitionId.Value);

            // derived, recipe.PortionUnit'in TEK biriminin değerleridir (bkz. DeriveAllergenInfoRecursiveAsync);
            // hedef tanımın "per base unit" konvansiyonuna çevrilir (bkz. Ingredient.ConvertUnitCostToBaseUnit
            // İLE AYNI matematik - miktar çarpılırken yoğunluk bölünür).
            var baseUnitsPerPortionUnit = targetDefinition.ConvertToBaseUnit(1, recipe.PortionUnit);

            targetDefinition.SetAllergenInfo(
                derived.Tags,
                derived.Calories.HasValue ? derived.Calories.Value / baseUnitsPerPortionUnit : null,
                derived.Protein.HasValue ? derived.Protein.Value / baseUnitsPerPortionUnit : null,
                derived.Fat.HasValue ? derived.Fat.Value / baseUnitsPerPortionUnit : null,
                derived.Carbs.HasValue ? derived.Carbs.Value / baseUnitsPerPortionUnit : null);

            await _ingredientDefinitionRepository.UpdateAsync(targetDefinition, autoSave: true);
        }

        /// <summary>
        /// bkz. REST-179 - CalculateCostRecursiveAsync İLE AYNI özyinelemeli ağaç yürüyüşü/döngü
        /// koruması (ancestorPath/maxDepth=5), ama maliyet yerine alerjen UNION'ı + nutrisyon TOPLAMI
        /// hesaplar. Dönüş değeri, verilen reçetenin PortionUnit'inin TEK BİRİMİ içindir (Items/
        /// SubRecipes toplamı sonunda PortionSize'a bölünür - RecipeManager'ın "1 PortionUnit için"
        /// konvansiyonu, bkz. CalculateSubRecipeContribution). Nutrisyon alanlarında herhangi bir
        /// bileşenin değeri bilinmiyorsa (null) o alanın TOPLAMI da null kalır - eksik veri sessizce
        /// yutulmayıp "bilinmiyor" olarak yansır.
        /// </summary>
        private async Task<AllergenDerivationResult> DeriveAllergenInfoRecursiveAsync(
            Recipe recipe, HashSet<Guid> ancestorPath, int depth)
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
                var tags = AllergenType.None;
                decimal calories = 0, protein = 0, fat = 0, carbs = 0;
                bool caloriesUnknown = false, proteinUnknown = false, fatUnknown = false, carbsUnknown = false;

                var ingredientDefinitionIds = _recipeManager.GetRequiredIngredients(recipe).Keys.ToList();
                var definitionDict = await GetIngredientDefinitionsAsync(ingredientDefinitionIds);

                foreach (var item in recipe.Items)
                {
                    var definition = definitionDict[item.IngredientDefinitionId];
                    var baseQuantity = definition.ConvertToBaseUnit(item.Quantity, item.UnitCode);

                    tags |= definition.AllergenTags;

                    if (definition.CaloriesPerBaseUnit.HasValue) calories += baseQuantity * definition.CaloriesPerBaseUnit.Value; else caloriesUnknown = true;
                    if (definition.ProteinPerBaseUnit.HasValue) protein += baseQuantity * definition.ProteinPerBaseUnit.Value; else proteinUnknown = true;
                    if (definition.FatPerBaseUnit.HasValue) fat += baseQuantity * definition.FatPerBaseUnit.Value; else fatUnknown = true;
                    if (definition.CarbsPerBaseUnit.HasValue) carbs += baseQuantity * definition.CarbsPerBaseUnit.Value; else carbsUnknown = true;
                }

                foreach (var link in recipe.SubRecipes)
                {
                    var subRecipe = await _recipeRepository.GetAsync(link.SubRecipeId);

                    if (subRecipe.OutputIngredientDefinitionId.HasValue)
                    {
                        // Stoklanan - kendi tanımından DOĞRUDAN oku (recurse YOK, bkz. job'ın BFS
                        // sıralaması: bu değer o job çalışmasında zaten güncel).
                        var definition = await _ingredientDefinitionRepository.GetAsync(subRecipe.OutputIngredientDefinitionId.Value);
                        var baseQuantity = definition.ConvertToBaseUnit(link.Quantity, subRecipe.PortionUnit);

                        tags |= definition.AllergenTags;

                        if (definition.CaloriesPerBaseUnit.HasValue) calories += baseQuantity * definition.CaloriesPerBaseUnit.Value; else caloriesUnknown = true;
                        if (definition.ProteinPerBaseUnit.HasValue) protein += baseQuantity * definition.ProteinPerBaseUnit.Value; else proteinUnknown = true;
                        if (definition.FatPerBaseUnit.HasValue) fat += baseQuantity * definition.FatPerBaseUnit.Value; else fatUnknown = true;
                        if (definition.CarbsPerBaseUnit.HasValue) carbs += baseQuantity * definition.CarbsPerBaseUnit.Value; else carbsUnknown = true;
                    }
                    else
                    {
                        // Phantom - özyinelemeli (kendi PortionUnit'inin tek birimi cinsinden döner),
                        // sonra kullanılan miktarla (parent'ın bir batch'i için) çarpılır.
                        var subResult = await DeriveAllergenInfoRecursiveAsync(subRecipe, ancestorPath, depth + 1);

                        tags |= subResult.Tags;

                        if (subResult.Calories.HasValue) calories += link.Quantity * subResult.Calories.Value; else caloriesUnknown = true;
                        if (subResult.Protein.HasValue) protein += link.Quantity * subResult.Protein.Value; else proteinUnknown = true;
                        if (subResult.Fat.HasValue) fat += link.Quantity * subResult.Fat.Value; else fatUnknown = true;
                        if (subResult.Carbs.HasValue) carbs += link.Quantity * subResult.Carbs.Value; else carbsUnknown = true;
                    }
                }

                return new AllergenDerivationResult
                {
                    Tags = tags,
                    Calories = caloriesUnknown ? null : calories / recipe.PortionSize,
                    Protein = proteinUnknown ? null : protein / recipe.PortionSize,
                    Fat = fatUnknown ? null : fat / recipe.PortionSize,
                    Carbs = carbsUnknown ? null : carbs / recipe.PortionSize
                };
            }
            finally
            {
                ancestorPath.Remove(recipe.Id);
            }
        }

        /// <summary>bkz. DeriveAllergenInfoRecursiveAsync - tek bir reçetenin PortionUnit'inin tek birimi için sonuç.</summary>
        private class AllergenDerivationResult
        {
            public AllergenType Tags { get; set; }
            public decimal? Calories { get; set; }
            public decimal? Protein { get; set; }
            public decimal? Fat { get; set; }
            public decimal? Carbs { get; set; }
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

            await ValidateRecipeScopeAsync(recipe.OutputProductVariantId, recipe.OutputIngredientDefinitionId, distinctIds, excludeRecipeId: id);

            recipe.SetOrganizationUnits(distinctIds);
            await _recipeRepository.UpdateAsync(recipe);

            return await MapToRecipeDtoWithDetailsAsync(recipe);
        }

        /* ========================================
         * VERSİYONLAMA (REST-177)
         * ======================================== */

        public async Task<List<RecipeVersionSummaryDto>> GetVersionListAsync(Guid id)
        {
            var recipe = await _recipeRepository.GetAsync(id);
            var versions = await _recipeVersionRepository.GetListByRecipeIdAsync(id);

            var list = new List<RecipeVersionSummaryDto>
            {
                new RecipeVersionSummaryDto
                {
                    Id = recipe.Id,
                    VersionNumber = recipe.CurrentVersionNumber,
                    ValidFrom = recipe.CurrentVersionValidFrom,
                    ValidTo = null, // Canlı sürüm
                    ItemCount = recipe.Items.Count,
                    SubRecipeCount = recipe.SubRecipes.Count
                }
            };

            list.AddRange(versions.OrderByDescending(v => v.VersionNumber).Select(v => new RecipeVersionSummaryDto
            {
                Id = v.Id,
                VersionNumber = v.VersionNumber,
                ValidFrom = v.ValidFrom,
                ValidTo = v.ValidTo,
                ItemCount = v.Items.Count,
                SubRecipeCount = v.SubRecipes.Count
            }));

            return list;
        }

        public async Task<RecipeVersionDetailDto> GetVersionAtDateAsync(Guid id, DateTime asOf)
        {
            var recipe = await _recipeRepository.GetAsync(id);

            if (asOf >= recipe.CurrentVersionValidFrom)
            {
                return await MapToVersionDetailDtoAsync(
                    recipe.Id, recipe.CurrentVersionNumber, recipe.CurrentVersionValidFrom, validTo: null, isCurrent: true,
                    recipe.PortionSize, recipe.PortionUnit, recipe.OutputIngredientDefinitionId,
                    recipe.Items.Select(i => (i.IngredientDefinitionId, i.Quantity, i.UnitCode, i.Notes, i.DisplayOrder)),
                    recipe.SubRecipes.Select(sr => (sr.SubRecipeId, sr.Quantity, sr.Notes, sr.DisplayOrder)));
            }

            var version = await _recipeVersionRepository.FindValidAsync(id, asOf);
            if (version == null)
            {
                throw new BusinessException(RecipeErrorCodes.NoVersionFoundForDate)
                    .WithData("RecipeId", id)
                    .WithData("AsOf", asOf);
            }

            return await MapToVersionDetailDtoAsync(
                recipe.Id, version.VersionNumber, version.ValidFrom, version.ValidTo, isCurrent: false,
                version.PortionSize, version.PortionUnit, version.OutputIngredientDefinitionId,
                version.Items.Select(i => (i.IngredientDefinitionId, i.Quantity, i.UnitCode, i.Notes, DisplayOrder: 0)),
                version.SubRecipes.Select(sr => (sr.SubRecipeId, sr.Quantity, sr.Notes, DisplayOrder: 0)));
        }

        /// <summary>
        /// bkz. REST-177 kabul kriteri #4 - GÜNCEL malzeme fiyatlarıyla hesaplanır: fark yalnızca
        /// REÇETE bileşimindeki değişikliği yansıtır, aradaki malzeme fiyat dalgalanmasıyla
        /// karışmaz (sistemde zaten tarihsel malzeme fiyatı hiç tutulmuyor - bkz. plan
        /// dokümanının "Kapsam Dışı" bölümü). Mevcut RecipeManager.CalculateRecipeCost/
        /// CalculateCostRecursiveAsync AYNEN yeniden kullanılır - her iki taraf da (canlı Recipe
        /// ya da geçmiş bir RecipeVersion'dan inşa edilen, HİÇ persist edilmeyen "sanal" bir
        /// Recipe) aynı kod yolundan geçer.
        /// </summary>
        [Authorize(Policy = RecipePermissions.Recipes.CalculateCost)]
        public async Task<RecipeVersionCompareDto> CompareVersionsAsync(Guid id, CompareRecipeVersionsDto input)
        {
            var recipe = await _recipeRepository.GetAsync(id);

            var from = await ResolveComparisonSideAsync(recipe, input.FromVersionNumber);
            var to = await ResolveComparisonSideAsync(recipe, input.ToVersionNumber);

            var fromCost = await CalculateCostDtoAsync(from.Recipe, targetOrganizationUnitId: null);
            var toCost = await CalculateCostDtoAsync(to.Recipe, targetOrganizationUnitId: null);

            return BuildCompareDto(recipe.Id, from, fromCost, to, toCost);
        }

        /// <summary>
        /// Karşılaştırmanın bir tarafını (canlı Recipe ya da kapanmış bir RecipeVersion) çözer.
        /// versionNumber null İSE VEYA zaten canlı versiyon numarasıyla eşleşiyorsa canlı Recipe -
        /// AdvanceVersion HER ZAMAN artırdığından kapanmış bir versiyon canlıyla asla aynı numarayı
        /// taşıyamaz, bu yüzden bu eşleşme güvenle "kullanıcı zaten güncel versiyonu istedi" demektir.
        /// </summary>
        private async Task<(Recipe Recipe, int VersionNumber, DateTime ValidFrom, DateTime? ValidTo, bool IsCurrent)> ResolveComparisonSideAsync(
            Recipe recipe, int? versionNumber)
        {
            if (!versionNumber.HasValue || versionNumber.Value == recipe.CurrentVersionNumber)
            {
                return (recipe, recipe.CurrentVersionNumber, recipe.CurrentVersionValidFrom, null, true);
            }

            var version = await _recipeVersionRepository.FindByVersionNumberAsync(recipe.Id, versionNumber.Value);
            if (version == null)
            {
                throw new BusinessException(RecipeErrorCodes.RecipeVersionNotFound)
                    .WithData("RecipeId", recipe.Id)
                    .WithData("VersionNumber", versionNumber.Value);
            }

            // bkz. REST-177: OrganizationUnits versiyonlanmıyor (dağıtım kararı, içerik değil) -
            // maliyet her iki taraf için de reçetenin GÜNCEL şube kapsamıyla hesaplanır, aksi halde
            // iki taraf farklı şube maliyetleriyle kıyaslanmış olurdu.
            var virtualRecipe = BuildVirtualRecipe(
                recipe.Id, recipe.OutputProductVariantId, version.PortionSize, version.PortionUnit,
                version.OutputIngredientDefinitionId, recipe.OrganizationUnitIds,
                version.Items.Select(i => (i.IngredientDefinitionId, i.Quantity, i.UnitCode, i.Notes)),
                version.SubRecipes.Select(sr => (sr.SubRecipeId, sr.Quantity, sr.Notes)));

            return (virtualRecipe, version.VersionNumber, version.ValidFrom, version.ValidTo, false);
        }

        /// <summary>
        /// Geçmiş bir RecipeVersion'dan, HİÇ persist edilmeyen (yalnızca CalculateCostDtoAsync'e
        /// beslemek için) geçici bir Recipe nesnesi inşa eder - mevcut maliyet hesaplama kod
        /// yolunu (RecipeManager.CalculateRecipeCost, CalculateCostRecursiveAsync'in özyinelemeli
        /// alt reçete mantığı dahil) TEKRAR YAZMADAN aynen kullanabilmek için.
        /// </summary>
        private Recipe BuildVirtualRecipe(
            Guid recipeId, Guid? outputProductVariantId, decimal portionSize, string portionUnit,
            Guid? outputIngredientDefinitionId, IEnumerable<Guid> organizationUnitIds,
            IEnumerable<(Guid IngredientDefinitionId, decimal Quantity, string UnitCode, string? Notes)> items,
            IEnumerable<(Guid SubRecipeId, decimal Quantity, string? Notes)> subRecipes)
        {
            var virtualRecipe = new Recipe(recipeId, outputProductVariantId, portionSize, portionUnit, organizationUnitIds: organizationUnitIds);

            foreach (var item in items)
            {
                virtualRecipe.AddItem(item.IngredientDefinitionId, item.Quantity, item.UnitCode, item.Notes);
            }

            if (outputIngredientDefinitionId.HasValue)
            {
                virtualRecipe.SetOutputIngredientDefinition(outputIngredientDefinitionId);
            }

            foreach (var subRecipe in subRecipes)
            {
                virtualRecipe.AddSubRecipe(subRecipe.SubRecipeId, subRecipe.Quantity, subRecipe.Notes);
            }

            return virtualRecipe;
        }

        private static RecipeVersionCompareDto BuildCompareDto(
            Guid recipeId,
            (Recipe Recipe, int VersionNumber, DateTime ValidFrom, DateTime? ValidTo, bool IsCurrent) from,
            RecipeCostDto fromCost,
            (Recipe Recipe, int VersionNumber, DateTime ValidFrom, DateTime? ValidTo, bool IsCurrent) to,
            RecipeCostDto toCost)
        {
            var dto = new RecipeVersionCompareDto
            {
                RecipeId = recipeId,
                FromVersionNumber = from.VersionNumber,
                FromValidFrom = from.ValidFrom,
                FromValidTo = from.ValidTo,
                IsFromCurrent = from.IsCurrent,
                FromCostPerPortion = fromCost.CostPerPortion,
                ToVersionNumber = to.VersionNumber,
                ToValidFrom = to.ValidFrom,
                ToValidTo = to.ValidTo,
                IsToCurrent = to.IsCurrent,
                ToCostPerPortion = toCost.CostPerPortion,
                Currency = toCost.Currency,
                CostPerPortionDifference = toCost.CostPerPortion - fromCost.CostPerPortion
            };

            var fromItemsById = fromCost.ItemCosts.ToDictionary(i => i.IngredientDefinitionId);
            var toItemsById = toCost.ItemCosts.ToDictionary(i => i.IngredientDefinitionId);

            foreach (var toItem in toCost.ItemCosts)
            {
                if (!fromItemsById.TryGetValue(toItem.IngredientDefinitionId, out var fromItem))
                {
                    dto.AddedItems.Add(toItem);
                }
                else if (fromItem.Quantity != toItem.Quantity || fromItem.UnitCode != toItem.UnitCode)
                {
                    dto.ChangedItems.Add(new RecipeVersionItemChangeDto
                    {
                        IngredientDefinitionId = toItem.IngredientDefinitionId,
                        IngredientName = toItem.IngredientName,
                        OldQuantity = fromItem.Quantity,
                        OldUnitCode = fromItem.UnitCode,
                        NewQuantity = toItem.Quantity,
                        NewUnitCode = toItem.UnitCode,
                        OldCost = fromItem.TotalCost,
                        NewCost = toItem.TotalCost
                    });
                }
            }

            foreach (var fromItem in fromCost.ItemCosts)
            {
                if (!toItemsById.ContainsKey(fromItem.IngredientDefinitionId))
                {
                    dto.RemovedItems.Add(fromItem);
                }
            }

            var fromSubById = fromCost.SubRecipeCosts.ToDictionary(sr => sr.SubRecipeId);
            var toSubById = toCost.SubRecipeCosts.ToDictionary(sr => sr.SubRecipeId);

            foreach (var toSub in toCost.SubRecipeCosts)
            {
                if (!fromSubById.TryGetValue(toSub.SubRecipeId, out var fromSub))
                {
                    dto.AddedSubRecipes.Add(toSub);
                }
                else if (fromSub.Quantity != toSub.Quantity)
                {
                    dto.ChangedSubRecipes.Add(new RecipeVersionSubRecipeChangeDto
                    {
                        SubRecipeId = toSub.SubRecipeId,
                        SubRecipeName = toSub.SubRecipeName,
                        OldQuantity = fromSub.Quantity,
                        NewQuantity = toSub.Quantity,
                        OldCost = fromSub.TotalCost,
                        NewCost = toSub.TotalCost
                    });
                }
            }

            foreach (var fromSub in fromCost.SubRecipeCosts)
            {
                if (!toSubById.ContainsKey(fromSub.SubRecipeId))
                {
                    dto.RemovedSubRecipes.Add(fromSub);
                }
            }

            return dto;
        }

        /// <summary>MapToRecipeDtoListWithDetailsAsync'in versiyon (canlı ya da kapanmış) hali - isim çözümlemesi aynı desen.</summary>
        private async Task<RecipeVersionDetailDto> MapToVersionDetailDtoAsync(
            Guid recipeId, int versionNumber, DateTime validFrom, DateTime? validTo, bool isCurrent,
            decimal portionSize, string portionUnit, Guid? outputIngredientDefinitionId,
            IEnumerable<(Guid IngredientDefinitionId, decimal Quantity, string UnitCode, string? Notes, int DisplayOrder)> items,
            IEnumerable<(Guid SubRecipeId, decimal Quantity, string? Notes, int DisplayOrder)> subRecipes)
        {
            var itemList = items.ToList();
            var subRecipeList = subRecipes.ToList();

            var subRecipeIds = subRecipeList.Select(sr => sr.SubRecipeId).ToList();
            var subRecipeDict = subRecipeIds.Count > 0
                ? (await _recipeRepository.GetListAsync(r => subRecipeIds.Contains(r.Id))).ToDictionary(r => r.Id)
                : new Dictionary<Guid, Recipe>();

            var definitionIds = itemList.Select(i => i.IngredientDefinitionId)
                .Concat(subRecipeDict.Values.Where(r => r.OutputIngredientDefinitionId.HasValue).Select(r => r.OutputIngredientDefinitionId!.Value))
                .ToList();
            if (outputIngredientDefinitionId.HasValue)
            {
                definitionIds.Add(outputIngredientDefinitionId.Value);
            }
            definitionIds = definitionIds.Distinct().ToList();

            var definitionDict = definitionIds.Count > 0
                ? (await _ingredientDefinitionRepository.GetListAsync(d => definitionIds.Contains(d.Id))).ToDictionary(d => d.Id)
                : new Dictionary<Guid, IngredientDefinition>();

            return new RecipeVersionDetailDto
            {
                RecipeId = recipeId,
                VersionNumber = versionNumber,
                ValidFrom = validFrom,
                ValidTo = validTo,
                IsCurrent = isCurrent,
                PortionSize = portionSize,
                PortionUnit = portionUnit,
                OutputIngredientDefinitionId = outputIngredientDefinitionId,
                OutputIngredientDefinitionName = outputIngredientDefinitionId.HasValue &&
                    definitionDict.TryGetValue(outputIngredientDefinitionId.Value, out var outputDefinition)
                        ? outputDefinition.Name
                        : null,
                Items = itemList.Select(i => new RecipeItemDto
                {
                    IngredientDefinitionId = i.IngredientDefinitionId,
                    IngredientName = definitionDict.TryGetValue(i.IngredientDefinitionId, out var definition) ? definition.Name : i.IngredientDefinitionId.ToString(),
                    IngredientCode = definitionDict.TryGetValue(i.IngredientDefinitionId, out var definition2) ? definition2.Code : null,
                    Quantity = i.Quantity,
                    UnitCode = i.UnitCode,
                    DisplayOrder = i.DisplayOrder,
                    Notes = i.Notes
                }).ToList(),
                SubRecipes = subRecipeList.Select(sr =>
                {
                    subRecipeDict.TryGetValue(sr.SubRecipeId, out var subRecipe);
                    var subOutputIngredientDefinitionId = subRecipe?.OutputIngredientDefinitionId;

                    return new RecipeSubRecipeDto
                    {
                        SubRecipeId = sr.SubRecipeId,
                        SubRecipeName = subRecipe?.Name,
                        SubRecipePortionSize = subRecipe?.PortionSize ?? 0,
                        SubRecipePortionUnit = subRecipe?.PortionUnit,
                        IsStockTracked = subOutputIngredientDefinitionId.HasValue,
                        IngredientDefinitionId = subOutputIngredientDefinitionId,
                        IngredientDefinitionName = subOutputIngredientDefinitionId.HasValue &&
                            definitionDict.TryGetValue(subOutputIngredientDefinitionId.Value, out var subDefinition)
                                ? subDefinition.Name
                                : null,
                        Quantity = sr.Quantity,
                        DisplayOrder = sr.DisplayOrder,
                        Notes = sr.Notes
                    };
                }).ToList()
            };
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
        private async Task ValidateRecipeScopeAsync(Guid? outputProductVariantId, Guid? outputIngredientDefinitionId, List<Guid> organizationUnitIds, Guid? excludeRecipeId = null)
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

            if (!outputProductVariantId.HasValue && !outputIngredientDefinitionId.HasValue)
            {
                return;
            }

            var isNewTenantWide = organizationUnitIds.Count == 0;

            var existingActiveRecipes = outputProductVariantId.HasValue
                ? await _recipeRepository.GetListAsync(r => r.OutputProductVariantId == outputProductVariantId.Value && r.IsActive)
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

            // bkz. REST-202/203: çıktı türüne göre yalnızca ilgili cross-module veriyi çek.
            // Gösterilen isim varyantın DEĞİL, sahibi Product'ın adı (tek varyantlı üründe
            // kullanıcı için "varyant" görünmez bir kavram kalmalı - bkz. REST-203).
            string? outputProductName = null;
            if (recipe.OutputProductVariantId.HasValue)
            {
                var variant = await _productVariantRepository.GetAsync(recipe.OutputProductVariantId.Value);
                var product = await _productRepository.GetAsync(variant.ProductId);
                outputProductName = variant.Name != null ? $"{product.Name} - {variant.Name}" : product.Name;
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
                OutputProductVariantId = recipe.OutputProductVariantId,
                OutputProductName = outputProductName,
                OutputIngredientDefinitionId = recipe.OutputIngredientDefinitionId,
                OutputIngredientDefinitionName = outputIngredientDefinitionName,
                TotalCost = costResult.TotalCost,
                CostPerPortion = costResult.CostPerPortion,
                Currency = costResult.Currency,
                ItemCosts = costResult.ItemCosts.Select(ic => new RecipeItemCostDto
                {
                    IngredientDefinitionId = ic.IngredientDefinitionId,
                    IngredientName = ic.IngredientName,
                    Quantity = ic.Quantity,
                    UnitCode = ic.UnitCode,
                    QuantityInBaseUnit = ic.QuantityInBaseUnit,
                    BaseUnitCode = ic.BaseUnitCode,
                    UnitCost = ic.UnitCost,
                    TotalCost = ic.TotalCost,
                    WastePercentage = ic.WastePercentage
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
                IngredientDefinitionId = definition.Id,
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
                return targetOrganizationUnitId ?? _currentOu.Id;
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
            var definitionIds = recipe.Items.Select(i => i.IngredientDefinitionId).Distinct().ToList();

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
                var definition = definitionDict[item.IngredientDefinitionId];
                var stock = stockByDefinitionId[item.IngredientDefinitionId];

                var conversionFactor = definition.ConvertToBaseUnit(1, item.UnitCode);

                costMap[item.IngredientDefinitionId] = new IngredientCostInfo
                {
                    IngredientDefinitionId = definition.Id,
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
        private async Task<List<RecipeDto>> MapToRecipeDtoListWithDetailsAsync(
            List<Recipe> recipes,
            Guid? targetOrganizationUnitId = null)
        {
            if (recipes.Count == 0)
            {
                return new List<RecipeDto>();
            }

            // ✅ Cross-module: ProductVariant + sahibi Product bilgilerini toplu çek (bkz. REST-202 -
            // yalnızca çıktısı ProductVariant olan reçeteler için; REST-203 - çıktı artık Product
            // değil ProductVariant, gösterim adı için sahibi Product da ayrıca çekilir).
            var productVariantIds = recipes.Where(r => r.OutputProductVariantId.HasValue).Select(r => r.OutputProductVariantId!.Value).Distinct().ToList();
            var variantDict = productVariantIds.Any()
                ? (await _productVariantRepository.GetListAsync(v => productVariantIds.Contains(v.Id))).ToDictionary(v => v.Id)
                : new Dictionary<Guid, ProductVariant>();

            var ownerProductIds = variantDict.Values.Select(v => v.ProductId).Distinct().ToList();
            var productDict = ownerProductIds.Any()
                ? (await _productRepository.GetListAsync(p => ownerProductIds.Contains(p.Id))).ToDictionary(p => p.Id)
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
                .SelectMany(r => r.Items.Select(i => i.IngredientDefinitionId))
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
                r => ResolveEffectiveOrganizationUnitId(r, targetOrganizationUnitId));

            // bkz. REST-202/203: ProductOrganizationUnit.Cost kaydı yalnızca çıktısı ProductVariant olan reçetelerde vardır.
            var costLookupPairs = recipes
                .Where(r => r.OutputProductVariantId.HasValue && effectiveOuByRecipeId[r.Id].HasValue)
                .Select(r => (ProductVariantId: r.OutputProductVariantId!.Value, OrganizationUnitId: effectiveOuByRecipeId[r.Id]!.Value))
                .Distinct()
                .ToList();

            var costDict = new Dictionary<(Guid ProductVariantId, Guid OrganizationUnitId), ProductOrganizationUnit>();
            if (costLookupPairs.Any())
            {
                var costProductVariantIds = costLookupPairs.Select(p => p.ProductVariantId).Distinct().ToList();
                var costOrganizationUnitIds = costLookupPairs.Select(p => p.OrganizationUnitId).Distinct().ToList();

                using (_dataFilter.Disable<IMultiOrganizationUnit>())
                {
                    var productOrganizationUnits = await _productOrganizationUnitRepository.GetListAsync(
                        x => costProductVariantIds.Contains(x.ProductVariantId) && costOrganizationUnitIds.Contains(x.OrganizationUnitId));

                    costDict = productOrganizationUnits.ToDictionary(x => (x.ProductVariantId, x.OrganizationUnitId));
                }
            }

            var result = new List<RecipeDto>();

            foreach (var recipe in recipes)
            {
                var variant = recipe.OutputProductVariantId.HasValue && variantDict.TryGetValue(recipe.OutputProductVariantId.Value, out var v) ? v : null;
                var product = variant != null && productDict.TryGetValue(variant.ProductId, out var p) ? p : null;
                var outputProductName = variant?.Name != null ? $"{product?.Name} - {variant.Name}" : product?.Name;

                var organizationUnitNames = recipe.IsTenantWide
                    ? new List<string>()
                    : recipe.OrganizationUnitIds
                        .Select(id => organizationUnitNameById.TryGetValue(id, out var name) ? name : id.ToString())
                        .ToList();

                var effectiveOu = effectiveOuByRecipeId[recipe.Id];
                decimal? costPerPortion = null;
                var currency = variant?.Currency;

                if (variant != null && effectiveOu.HasValue && costDict.TryGetValue((variant.Id, effectiveOu.Value), out var productOrganizationUnit))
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
                    OutputProductVariantId = recipe.OutputProductVariantId,
                    OutputProductName = outputProductName, // Cross-module data
                    Name = recipe.Name,
                    Description = recipe.Description,
                    PortionSize = recipe.PortionSize,
                    PortionUnit = recipe.PortionUnit,
                    IsActive = recipe.IsActive,
                    CurrentVersionNumber = recipe.CurrentVersionNumber,
                    CurrentVersionValidFrom = recipe.CurrentVersionValidFrom,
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
                        if (!definitionDict.TryGetValue(item.IngredientDefinitionId, out var definition))
                        {
                            throw new BusinessException(RecipeErrorCodes.IngredientDefinitionNotFound)
                                .WithData("IngredientId", item.IngredientDefinitionId)
                                .WithData("RecipeItemId", item.Id);
                        }

                        return new RecipeItemDto
                        {
                            Id = item.Id,
                            IngredientDefinitionId = item.IngredientDefinitionId,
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
