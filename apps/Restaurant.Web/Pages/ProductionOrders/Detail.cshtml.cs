using Microsoft.AspNetCore.Mvc;
using System;

namespace Restaurant.Inventory.Web.Pages.ProductionOrders;

public class DetailModel : InventoryPageModel
{
    [BindProperty(SupportsGet = true)]
    public Guid Id { get; set; }
}
