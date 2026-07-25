using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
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
        /// Hangi ürün için reçete (Product modülünden referans)
        /// </summary>
        public Guid ProductId { get; private set; }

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
        /// Bu reçete başka reçete(ler)i alt bileşen olarak kullanıyor mu?
        /// Eski implementasyon "Subrecipes is null" kontrolü yapıyordu; Subrecipes bir string olup
        /// constructor'larda hep string.Empty ile başlatıldığından bu kontrol asla true olmuyor ve
        /// && kısa devresi yüzünden sonuç girdiden bağımsız her zaman false dönüyordu.
        /// </summary>
        public bool IsSubRecipe =>
            !string.IsNullOrWhiteSpace(Subrecipes) &&
            (JsonSerializer.Deserialize<List<Guid>>(Subrecipes)?.Count ?? 0) > 0;

        /// <summary>
        /// Reçete kalemleri (hangi ingredient'ler, ne kadar)
        /// </summary>
        public List<RecipeItem> Items { get; private set; }

        public string Subrecipes { get; private set; }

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

        private Recipe()
        {
            Items = new List<RecipeItem>();
            OrganizationUnits = new List<RecipeOrganizationUnit>();
            Subrecipes = string.Empty;
        }

        public Recipe(
            Guid id,
            Guid productId,
            decimal portionSize = 1,
            string portionUnit = "pcs",
            string? name = null,
            IEnumerable<Guid>? organizationUnitIds = null
        ) : base(id)
        {
            ProductId = productId;
            SetPortionSize(portionSize, portionUnit);
            Name = name;
            IsActive = true;
            Items = new List<RecipeItem>();
            OrganizationUnits = new List<RecipeOrganizationUnit>();
            SetOrganizationUnits(organizationUnitIds ?? Enumerable.Empty<Guid>());
            Subrecipes = string.Empty;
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
            Guid ingredientId,
            decimal quantity,
            string unitCode,
            string? notes = null
        )
        {
            // Aynı ingredient zaten var mı?
            var existingItem = Items.FirstOrDefault(x => x.IngredientId == ingredientId);
            if (existingItem != null)
            {
                throw new InvalidOperationException(
                    $"Ingredient {ingredientId} already exists in recipe. Use UpdateItem to modify."
                );
            }

            var item = new RecipeItem(
                Guid.NewGuid(),
                ingredientId,
                quantity,
                unitCode,
                notes
            );

            Items.Add(item);
        }

        /// <summary>
        /// Reçetedeki malzeme miktarını güncelle
        /// </summary>
        public void UpdateItem(Guid ingredientId, decimal newQuantity, string? newNotes = null)
        {
            var item = Items.FirstOrDefault(x => x.IngredientId == ingredientId);
            if (item == null)
            {
                throw new InvalidOperationException($"Ingredient {ingredientId} not found in recipe");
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
        public void RemoveItem(Guid ingredientId)
        {
            var item = Items.FirstOrDefault(x => x.IngredientId == ingredientId);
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
        public IEnumerable<(Guid IngredientId, decimal QuantityInBaseUnit)> CalculateRequiredIngredients(
            decimal numberOfPortions
        )
        {
            // Not: Bu method Ingredient'lerin base unit'ine dönüşüm için
            // RecipeCostCalculationService kullanacak (domain service)
            // Şimdilik sadece yapıyı kuruyoruz

            foreach (var item in Items)
            {
                yield return (item.IngredientId, item.Quantity * numberOfPortions);
            }
        }

        public void SetSubRecipes(List<Guid> subrecipeIds)
        {
            Subrecipes = JsonSerializer.Serialize(subrecipeIds);
        }
    }
}
