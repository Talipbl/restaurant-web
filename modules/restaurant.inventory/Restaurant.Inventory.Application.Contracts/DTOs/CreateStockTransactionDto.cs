using System;
using System.ComponentModel.DataAnnotations;

namespace Restaurant.Inventory.Dtos
{
    public class CreateStockTransactionDto
    {
        /// <summary>
        /// Tenant geneli malzeme tanımı (IngredientDefinition) ID'si - şubeye özel stok kaydı
        /// (Ingredient) değil. O anki (ambient) şubede bu tanım için henüz stok kaydı yoksa
        /// otomatik oluşturulur (bkz. InventoryManager.GetOrCreateIngredientAsync).
        /// </summary>
        [Required]
        public Guid IngredientDefinitionId { get; set; }

        /// <summary>
        /// Miktar. Alış/İade/Satış/Fire için pozitif olmalı.
        /// Düzeltme (Adjustment) için işaret yöne karar verir: pozitif = stok artışı, negatif = stok azalışı.
        /// </summary>
        [Required]
        public decimal Quantity { get; set; }

        [Required]
        [StringLength(10)]
        public string UnitCode { get; set; }

        [Required]
        [Range(1, 5)]
        public int Type { get; set; }

        /// <summary>
        /// Sadece Alış (Purchase) işleminde anlamlıdır; ağırlıklı ortalama maliyeti günceller.
        /// </summary>
        [Range(0, double.MaxValue)]
        public decimal? UnitCost { get; set; }

        [StringLength(100)]
        public string ReferenceNumber { get; set; }

        [StringLength(500)]
        public string Notes { get; set; }
    }
}
