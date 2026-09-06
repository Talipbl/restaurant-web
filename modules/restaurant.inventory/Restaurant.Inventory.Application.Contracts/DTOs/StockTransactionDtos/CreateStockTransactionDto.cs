using System;
using System.ComponentModel.DataAnnotations;

namespace Restaurant.Inventory.Dtos.StockTransactionDtos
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

        // Üst sınır Transfer'i de kapsar; aksi halde doğrulama hatası AppService'e ulaşmadan
        // fırlatılır ve daha anlamlı domain hatası çalışmaz.
        [Required]
        [Range(1, 6)]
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

        /// <summary>
        /// Yalnızca Alış ve İade için anlamlıdır.
        /// Doluysa miktar ilgili partiye yazılır; boşsa izlenmeyen kovaya gider.
        /// </summary>
        [StringLength(100)]
        public string BatchNumber { get; set; }

        /// <summary>bkz. BatchNumber. Doluyken BatchNumber ZORUNLUDUR.</summary>
        public DateTime? ExpirationDate { get; set; }
    }
}
