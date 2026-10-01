using System;

namespace Restaurant.Inventory.Dtos.IngredientDtos
{
    /// <summary>SKT'si yaklaşan veya geçen parti satırı.</summary>
    public class ExpiringBatchDto
    {
        public Guid Id { get; set; }

        public Guid IngredientId { get; set; }

        public string IngredientName { get; set; }

        public string IngredientCode { get; set; }

        public string BatchNumber { get; set; }

        public DateTime ExpirationDate { get; set; }

        public decimal Quantity { get; set; }

        public string BaseUnitCode { get; set; }

        /// <summary>Negatifse SKT zaten geçmiş demektir (henüz bir sonraki tüketimle otomatik zayi'ye dönüşmemiş).</summary>
        public int DaysUntilExpiration { get; set; }
    }
}
