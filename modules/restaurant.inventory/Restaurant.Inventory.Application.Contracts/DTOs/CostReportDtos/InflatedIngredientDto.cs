using System;

namespace Restaurant.Inventory.Dtos.CostReportDtos
{
    /// <summary>bkz. REST-178 - verilen tarih aralığında en çok zamlanan malzemeler listesindeki tek bir satır.</summary>
    public class InflatedIngredientDto
    {
        public Guid IngredientDefinitionId { get; set; }
        public string IngredientName { get; set; }
        public string IngredientCode { get; set; }
        public string Currency { get; set; }

        /// <summary>Aralıktaki İLK kaydın eski değeri.</summary>
        public decimal OldestCost { get; set; }

        /// <summary>Aralıktaki SON kaydın yeni değeri.</summary>
        public decimal LatestCost { get; set; }

        public decimal Delta { get; set; }

        /// <summary>Yüzde artış - OldestCost 0 ise null (bölme tanımsız).</summary>
        public decimal? PercentageChange { get; set; }

        public int ChangeCount { get; set; }
    }
}
