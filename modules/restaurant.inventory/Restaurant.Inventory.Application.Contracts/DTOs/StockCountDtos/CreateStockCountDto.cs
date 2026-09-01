using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;

namespace Restaurant.Inventory.Dtos.StockCountDtos
{
    public class CreateStockCountDto
    {
        public bool IsFullCount { get; set; }

        /// <summary>IsFullCount false ise zorunlu olan sayım kapsamı ID'leri.</summary>
        public List<Guid>? IngredientIds { get; set; }

        [StringLength(StockCountConsts.MaxNotesLength)]
        public string? Notes { get; set; }
    }
}
