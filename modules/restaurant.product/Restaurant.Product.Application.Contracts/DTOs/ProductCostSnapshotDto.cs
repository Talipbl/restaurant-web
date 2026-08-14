using System;

namespace Restaurant.Products.Dtos
{
    /// <summary>bkz. REST-201 - bir ürünün maliyet geçmişi drill-down satırı.</summary>
    public class ProductCostSnapshotDto
    {
        public DateTime ChangedAt { get; set; }
        public decimal Cost { get; set; }
        public string Currency { get; set; }
        public int SourceRecipeVersionNumber { get; set; }
    }
}
