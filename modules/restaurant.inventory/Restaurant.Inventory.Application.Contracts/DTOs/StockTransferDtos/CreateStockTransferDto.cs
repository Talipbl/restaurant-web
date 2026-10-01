using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;

namespace Restaurant.Inventory.Dtos.StockTransferDtos
{
    public class CreateStockTransferDto
    {
        public Guid DestinationOrganizationUnitId { get; set; }

        [StringLength(StockTransferConsts.MaxNotesLength)]
        public string? Notes { get; set; }

        // Bilerek [Required]/[MinLength] YOK - StockTransferMustHaveAtLeastOneLine domain
        // kuralı bir BusinessException olarak kalsın diye (bkz. CreateStockCountDto.IngredientIds
        // ile aynı gerekçe - ValidationInterceptor AppService gövdesinden ÖNCE çalışır).
        public List<CreateStockTransferLineDto> Lines { get; set; } = new();
    }
}
