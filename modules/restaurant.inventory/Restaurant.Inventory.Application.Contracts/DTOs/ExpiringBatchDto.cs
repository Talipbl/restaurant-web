using System;

namespace Restaurant.Inventory.Dtos
{
    /// <summary>bkz. REST-176 - SKT'si yaklaşan/geçen bir parti satırı.</summary>
    public class ExpiringBatchDto
    {
        public Guid Id { get; set; }

        public Guid IngredientDefinitionId { get; set; }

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
