using System;

namespace Restaurant.Inventory.Dtos.StockCountDtos
{
    public class StockCountLineDto
    {
        public int Id { get; set; }

        /// <summary>Şubeye özel stok kaydı (bkz. Ingredient) - IngredientDefinition DEĞİL.</summary>
        public Guid IngredientId { get; set; }

        public Guid IngredientDefinitionId { get; set; }

        public string IngredientName { get; set; }

        public string IngredientCode { get; set; }

        public string BaseUnitCode { get; set; }

        public decimal TheoreticalQuantity { get; set; }

        /// <summary>Null = sayılmadı. 0 = fiilen sıfır bulundu (bkz. REST-164 - null/sıfır ayrımı).</summary>
        public decimal? ActualQuantity { get; set; }

        public decimal UnitCostAtSnapshot { get; set; }

        public decimal? DifferenceQuantity { get; set; }

        public decimal? DifferenceAmount { get; set; }

        public bool IsCounted { get; set; }

        /// <summary>SnapshotTime sonrası bu malzemede stok hareketi oluşmuş mu (bkz. REST-167).</summary>
        public bool HasActivitySinceSnapshot { get; set; }
    }
}
