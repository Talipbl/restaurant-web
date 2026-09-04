using Microsoft.AspNetCore.Mvc;
using System;

namespace Restaurant.Inventory.Web.Pages.GoodsReceipts;

public class CreateModel : InventoryPageModel
{
    [BindProperty(SupportsGet = true)]
    public Guid PurchaseOrderId { get; set; }
}
