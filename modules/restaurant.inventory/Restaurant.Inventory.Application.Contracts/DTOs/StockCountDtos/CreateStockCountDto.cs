using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;

namespace Restaurant.Inventory.Dtos.StockCountDtos
{
    public class CreateStockCountDto
    {
        public bool IsFullCount { get; set; }

        /// <summary>IsFullCount false ise zorunlu - sayılacak Ingredient (şube stok kaydı) ID'leri (bkz. REST-165 kısmi sayım).</summary>
        public List<Guid>? IngredientIds { get; set; }

        [StringLength(StockCountConsts.MaxNotesLength)]
        public string? Notes { get; set; }
    }
}
