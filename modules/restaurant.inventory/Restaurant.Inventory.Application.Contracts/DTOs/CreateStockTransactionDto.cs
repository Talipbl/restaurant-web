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

        // REST-170: üst sınır 6'ya (Transfer) BİLEREK genişletildi - aksi halde ValidationInterceptor
        // AppService gövdesine hiç girmeden AbpValidationException fırlatır ve StockTransactionAppService.
        // CreateAsync'teki case StockTransactionType.Transfer (daha anlamlı InvalidTransactionType
        // BusinessException'ı) hiçbir zaman çalışmaz (bkz. StockCount.CreateStockCountDto.IngredientIds
        // ile aynı "DTO validation'ı domain hatasının önüne geçirme" tuzağı).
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
        /// bkz. REST-176 - yalnızca Alış/İade (Purchase/Return) için anlamlıdır. Doluysa eklenen
        /// miktar bu parti no + SKT'ye ait bir StockBatch'e yazılır; boşsa izlenmeyen kovaya.
        /// </summary>
        [StringLength(100)]
        public string BatchNumber { get; set; }

        /// <summary>bkz. BatchNumber. Doluyken BatchNumber ZORUNLUDUR.</summary>
        public DateTime? ExpirationDate { get; set; }
    }
}
