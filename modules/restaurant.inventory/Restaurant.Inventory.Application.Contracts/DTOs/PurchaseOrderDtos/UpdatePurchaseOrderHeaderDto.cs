using System;
using System.ComponentModel.DataAnnotations;

namespace Restaurant.Inventory.Dtos.PurchaseOrderDtos
{
    /// <summary>
    /// Sipariş başlığı alanları - satırlarla aynı kısıta tabidir: yalnızca Taslak/Onay Bekliyor
    /// durumunda düzenlenebilir (bkz. PurchaseOrderAppService.UpdateAsync).
    /// </summary>
    public class UpdatePurchaseOrderHeaderDto
    {
        public DateTime OrderDate { get; set; }

        public DateTime? ExpectedDeliveryDate { get; set; }

        [Required]
        [StringLength(PurchaseOrderConsts.MaxCurrencyLength)]
        public string Currency { get; set; }

        [StringLength(PurchaseOrderConsts.MaxNotesLength)]
        public string? Notes { get; set; }
    }
}
