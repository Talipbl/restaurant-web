using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using Volo.Abp;
using Volo.Abp.Domain.Entities.Auditing;

namespace Restaurant.Recipe
{

    /// <summary>
    /// Bir ürünün nasıl yapıldığını tanımlayan reçete
    /// </summary>
    public class Recipe : FullAuditedAggregateRoot<Guid>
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
        /// Reçete kalemleri (hangi ingredient'ler, ne kadar)
        /// </summary>
        private readonly List<RecipeItem> _items;
        public IReadOnlyList<RecipeItem> Items => _items.AsReadOnly();

        private Recipe()
        {
            _items = new List<RecipeItem>();
        }

        public Recipe(
            Guid id,
            Guid productId,
            decimal portionSize = 1,
            string portionUnit = "pcs",
            string? name = null
        ) : base(id)
        {
            ProductId = productId;
            SetPortionSize(portionSize, portionUnit);
            Name = name;
            IsActive = true;
            _items = new List<RecipeItem>();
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
            var existingItem = _items.FirstOrDefault(x => x.IngredientId == ingredientId);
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

            _items.Add(item);
        }

        /// <summary>
        /// Reçetedeki malzeme miktarını güncelle
        /// </summary>
        public void UpdateItem(Guid ingredientId, decimal newQuantity, string? newNotes = null)
        {
            var item = _items.FirstOrDefault(x => x.IngredientId == ingredientId);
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
            var item = _items.FirstOrDefault(x => x.IngredientId == ingredientId);
            if (item != null)
            {
                _items.Remove(item);
            }
        }

        /// <summary>
        /// Tüm kalemleri temizle
        /// </summary>
        public void ClearItems()
        {
            _items.Clear();
        }

        /// <summary>
        /// Reçetede en az bir malzeme var mı?
        /// </summary>
        public bool HasItems()
        {
            return _items.Any();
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

            foreach (var item in _items)
            {
                yield return (item.IngredientId, item.Quantity * numberOfPortions);
            }
        }
    }
}
