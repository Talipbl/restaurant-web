using System;
using System.Collections.Generic;
using System.Linq;
using Volo.Abp;
using Volo.Abp.Domain.Entities.Auditing;
using Volo.Abp.MultiTenancy;

namespace Restaurant.Recipes
{

    /// <summary>
    /// Bir ürünün nasıl yapıldığını tanımlayan reçete
    /// </summary>
    public class Recipe : FullAuditedAggregateRoot<Guid>, IMultiTenant
    {
        /// <summary>
        /// Reçetenin çıktısı satılan bir menü öğesiyse (Product modülünden referans) o ürünün
        /// SATILABİLİR BİRİMİ, yani ProductVariant (bkz. REST-203 - Product artık şemsiye katalog,
        /// gerçek fiyat/stok/reçete bağlantısı varyant seviyesinde). bkz. REST-202 -
        /// OutputIngredientDefinitionId ile en fazla biri dolu olabilir; ikisi de null ise bu
        /// reçete phantom bir demettir, yalnızca başka bir reçetede alt reçete olarak
        /// kullanılabilir (üretilebilir/satılabilir DEĞİLDİR).
        /// </summary>
        public Guid? OutputProductVariantId { get; private set; }

        /// <summary>
        /// Reçete adı (opsiyonel - ürün adı kullanılabilir)
        /// </summary>
        public string? Name { get; private set; }

        /// <summary>
        /// Açıklama / notlar
        /// </summary>
        public string? Description { get; private set; }

        /// <summary>
        /// Bu reçete kaç porsiyon/birim için? (varsayılan 1)
        /// </summary>
        public decimal PortionSize { get; private set; }

        /// <summary>
        /// Porsiyon birimi (örn: 1 adet pizza, 1 litre çorba)
        /// </summary>
        public string PortionUnit { get; private set; }

        /// <summary>
        /// Aktif mi? (eski reçeteleri pasif yapabiliriz, versiyon kontrolü için)
        /// </summary>
        public bool IsActive { get; private set; }

        /// <summary>
        /// Bu reçete başka reçete(ler)i alt bileşen olarak kullanıyor mu? (bkz. REST-174 - eski
        /// implementasyon bir JSON string alanı üzerinden çalışıyordu ve "Subrecipes is null"
        /// kontrolü girdiden bağımsız her zaman false dönüyordu; artık gerçek bir koleksiyon.)
        /// </summary>
        public bool IsSubRecipe => SubRecipes.Any();

        /// <summary>
        /// Reçete kalemleri (hangi ingredient'ler, ne kadar)
        /// </summary>
        public List<RecipeItem> Items { get; private set; }

        /// <summary>Bu reçetenin alt bileşen olarak kullandığı başka reçetelere bağlantıları (bkz. REST-174).</summary>
        public List<RecipeSubRecipe> SubRecipes { get; private set; }

        public Guid? TenantId {  get; private set; }

        /// <summary>
        /// Reçetenin geçerli olduğu şubeler. Boşsa tenant geneli (tüm şubelerde geçerli);
        /// dolu ise yalnızca listelenen şube(ler)de geçerli - bkz. IsTenantWide/IsAvailableIn.
        /// </summary>
        public List<RecipeOrganizationUnit> OrganizationUnits { get; private set; }

        /// <summary>
        /// Hiçbir şubeye özel değil - tüm şubelerde geçerli.
        /// </summary>
        public bool IsTenantWide => !OrganizationUnits.Any();

        public IReadOnlyList<Guid> OrganizationUnitIds => OrganizationUnits.Select(x => x.OrganizationUnitId).ToList();

        /// <summary>
        /// Reçetenin çıktısı stoklanan bir ara ürünse (bkz. REST-175 - Üretim/Prep hareketi) hangi
        /// Inventory.IngredientDefinition'a stok olarak girer. Doluysa bu reçete üretim emrine konu
        /// olabilir VE başka bir reçetede alt reçete olarak kullanıldığında "stoklanan" sayılır -
        /// ayrım artık ayrı bir bayrakla değil, bu alanın dolu olup olmamasından TÜRETİLİR (bkz.
        /// REST-202). OutputProductVariantId ile en fazla biri dolu olabilir (bkz. AssertSingleOutput).
        /// Tanımın var olup olmadığı ve birim uyumu (PortionUnit, bu tanımın GetRecipeUnits()
        /// listesinde olmalı) cross-module olduğundan Application katmanında doğrulanır, burada
        /// yalnızca opak bir Guid olarak tutulur.
        /// </summary>
        public Guid? OutputIngredientDefinitionId { get; private set; }

        /// <summary>
        /// bkz. REST-177 - "canlı" (bu satırın kendi Items/SubRecipes/PortionSize/PortionUnit/
        /// OutputIngredientDefinitionId'sinin) hangi versiyon numarasında olduğu. 1'den başlar;
        /// yapısal bir değişiklik (yalnızca Name/Description DEĞİL) her UpdateAsync'te önceki hal
        /// bir RecipeVersion'a donup ArtırılIr (bkz. AdvanceVersion).
        /// </summary>
        public int CurrentVersionNumber { get; private set; }

        /// <summary>bkz. CurrentVersionNumber - canlı içeriğin ne zamandan beri geçerli olduğu. RecipeVersion.ValidTo zincirinin devamıdır (boşluksuz/çakışmasız aralık).</summary>
        public DateTime CurrentVersionValidFrom { get; private set; }

        private Recipe()
        {
            Items = new List<RecipeItem>();
            OrganizationUnits = new List<RecipeOrganizationUnit>();
            SubRecipes = new List<RecipeSubRecipe>();
        }

        public Recipe(
            Guid id,
            Guid? outputProductVariantId,
            decimal portionSize = 1,
            string portionUnit = "pcs",
            string? name = null,
            IEnumerable<Guid>? organizationUnitIds = null,
            DateTime? createdAt = null
        ) : base(id)
        {
            OutputProductVariantId = outputProductVariantId;
            SetPortionSize(portionSize, portionUnit);
            Name = name;
            CurrentVersionNumber = 1;
            // bkz. REST-177 - domain entity IClock'a bağımlı olamaz; çağıran (RecipeAppService)
            // Clock.Now geçirir. createdAt verilmezse (ör. eski test fixture'ları) UtcNow'a düşer -
            // yalnızca "ilk versiyon ne zamandan beri geçerli" bilgisidir, kritik bir iş kuralı
            // DEĞİLDİR.
            CurrentVersionValidFrom = createdAt ?? DateTime.UtcNow;
            IsActive = true;
            Items = new List<RecipeItem>();
            OrganizationUnits = new List<RecipeOrganizationUnit>();
            SetOrganizationUnits(organizationUnitIds ?? Enumerable.Empty<Guid>());
            SubRecipes = new List<RecipeSubRecipe>();
        }

        /// <summary>
        /// Reçetenin geçerli olduğu şube listesini değiştirir. Boş liste = tenant geneli.
        /// </summary>
        public void SetOrganizationUnits(IEnumerable<Guid> organizationUnitIds)
        {
            OrganizationUnits = organizationUnitIds
                .Distinct()
                .Select(ouId => new RecipeOrganizationUnit(Guid.NewGuid(), ouId))
                .ToList();
        }

        /// <summary>
        /// Bu reçete verilen şubede geçerli mi? Tenant geneli reçeteler her şubede geçerlidir.
        /// </summary>
        public bool IsAvailableIn(Guid organizationUnitId)
        {
            return IsTenantWide || OrganizationUnits.Any(x => x.OrganizationUnitId == organizationUnitId);
        }

        public void SetPortionSize(decimal size, string unit)
        {
            if (size <= 0)
                throw new ArgumentException("Portion size must be positive");

            PortionSize = size;
            PortionUnit = Check.NotNullOrWhiteSpace(unit, nameof(unit), 20);
        }

        public void SetName(string? name)
        {
            Name = name;
        }

        public void SetDescription(string? description)
        {
            Description = description;
        }

        /// <summary>bkz. OutputIngredientDefinitionId - var olma/birim uyumu doğrulaması Application katmanında yapılır.</summary>
        public void SetOutputIngredientDefinition(Guid? ingredientDefinitionId)
        {
            if (ingredientDefinitionId.HasValue && OutputProductVariantId.HasValue)
            {
                throw new BusinessException(RecipeErrorCodes.RecipeCannotHaveBothOutputs)
                    .WithData("RecipeId", Id);
            }

            OutputIngredientDefinitionId = ingredientDefinitionId;
        }

        public void Activate()
        {
            IsActive = true;
        }

        public void Deactivate()
        {
            IsActive = false;
        }

        /// <summary>
        /// Reçeteye malzeme ekle
        /// </summary>
        public void AddItem(
            Guid ingredientDefinitionId,
            decimal quantity,
            string unitCode,
            string? notes = null
        )
        {
            // Aynı ingredient zaten var mı?
            var existingItem = Items.FirstOrDefault(x => x.IngredientDefinitionId == ingredientDefinitionId);
            if (existingItem != null)
            {
                throw new InvalidOperationException(
                    $"Ingredient {ingredientDefinitionId} already exists in recipe. Use UpdateItem to modify."
                );
            }

            var item = new RecipeItem(
                Guid.NewGuid(),
                ingredientDefinitionId,
                quantity,
                unitCode,
                notes
            );

            Items.Add(item);
        }

        /// <summary>
        /// Reçetedeki malzeme miktarını güncelle
        /// </summary>
        public void UpdateItem(Guid ingredientDefinitionId, decimal newQuantity, string? newNotes = null)
        {
            var item = Items.FirstOrDefault(x => x.IngredientDefinitionId == ingredientDefinitionId);
            if (item == null)
            {
                throw new InvalidOperationException($"Ingredient {ingredientDefinitionId} not found in recipe");
            }

            item.SetQuantity(newQuantity);

            if (newNotes != null)
            {
                item.SetNotes(newNotes);
            }
        }

        /// <summary>
        /// Reçeteden malzeme kaldır
        /// </summary>
        public void RemoveItem(Guid ingredientDefinitionId)
        {
            var item = Items.FirstOrDefault(x => x.IngredientDefinitionId == ingredientDefinitionId);
            if (item != null)
            {
                Items.Remove(item);
            }
        }

        /// <summary>
        /// Tüm kalemleri temizle
        /// </summary>
        public void ClearItems()
        {
            Items.Clear();
        }

        /// <summary>
        /// Reçetede en az bir malzeme var mı?
        /// </summary>
        public bool HasItems()
        {
            return Items.Any();
        }

        /// <summary>
        /// Belirli bir porsiyon için gerekli ingredient miktarlarını hesapla
        /// </summary>
        public IEnumerable<(Guid IngredientDefinitionId, decimal QuantityInBaseUnit)> CalculateRequiredIngredients(
            decimal numberOfPortions
        )
        {
            // Not: Bu method Ingredient'lerin base unit'ine dönüşüm için
            // RecipeCostCalculationService kullanacak (domain service)
            // Şimdilik sadece yapıyı kuruyoruz

            foreach (var item in Items)
            {
                yield return (item.IngredientDefinitionId, item.Quantity * numberOfPortions);
            }
        }

        /// <summary>
        /// Reçeteye alt reçete bağlantısı ekler (bkz. REST-174). Kendine referans (doğrudan
        /// döngü) ve içindeki tekrarlar burada ANINDA reddedilir; TRANSİTİF döngüler (A -> B ->
        /// A) başka reçetelerin verisine ihtiyaç duyduğundan burada DEĞİL, RecipeAppService'te
        /// (repository erişimi olan katman) tespit edilir.
        /// Phantom/stoklanan ayrımı artık burada bir bayrakla belirtilmez (bkz. REST-202) - alt
        /// reçetenin KENDİ OutputIngredientDefinitionId'sinden türetilir; quantity her zaman alt
        /// reçetenin KENDİ PortionUnit'i cinsindendir.
        /// </summary>
        public void AddSubRecipe(
            Guid subRecipeId,
            decimal quantity,
            string? notes = null,
            int displayOrder = 0)
        {
            if (subRecipeId == Id)
            {
                throw new BusinessException(RecipeErrorCodes.CircularSubRecipeReference)
                    .WithData("RecipeId", Id);
            }

            if (SubRecipes.Any(sr => sr.SubRecipeId == subRecipeId))
            {
                throw new BusinessException(RecipeErrorCodes.DuplicateSubrecipes)
                    .WithData("Subrecipes", subRecipeId);
            }

            SubRecipes.Add(new RecipeSubRecipe(
                Guid.NewGuid(), subRecipeId, quantity, notes, displayOrder));
        }

        /// <summary>Tüm alt reçete bağlantılarını temizler (bkz. UpdateAsync - clear + yeniden ekleme deseni, Items ile aynı).</summary>
        public void ClearSubRecipes()
        {
            SubRecipes.Clear();
        }

        /// <summary>
        /// bkz. REST-177 - yapısal bir değişiklik onaylandığında (RecipeAppService.UpdateAsync
        /// önce ESKİ hali bir RecipeVersion'a dondurduktan SONRA) çağrılır: canlı versiyon
        /// numarasını artırır ve "ne zamandan beri geçerli" damgasını yeniler. Bu, kapanan
        /// RecipeVersion'ın ValidTo'suyla (=asOf) birebir aynı olduğundan geçerlilik aralığı
        /// zincirinin boşluksuz/çakışmasız kalmasını sağlar.
        /// </summary>
        public void AdvanceVersion(DateTime asOf)
        {
            CurrentVersionNumber++;
            CurrentVersionValidFrom = asOf;
        }
    }
}
