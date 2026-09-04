using Microsoft.AspNetCore.Mvc;
using System;

namespace Restaurant.Inventory.Web.Pages.GoodsReceipts;

public class IndexModel : InventoryPageModel
{
    [BindProperty(SupportsGet = true)]
    public Guid? PurchaseOrderId { get; set; }
}
