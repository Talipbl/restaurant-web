using System;
using System.ComponentModel.DataAnnotations;

namespace Restaurant.Inventory.DTOs
{
    public class CreateStockTransactionDto
    {
        [Required]
        public Guid IngredientId { get; set; }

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
