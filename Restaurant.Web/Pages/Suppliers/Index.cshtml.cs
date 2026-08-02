using Microsoft.AspNetCore.Mvc;
using Restaurant.Inventory.Dtos.SupplierDtos;

namespace Restaurant.Inventory.Web.Pages.Suppliers;

public class IndexModel : InventoryPageModel
{
    [BindProperty]
    public CreateSupplierDto NewSupplier { get; set; } = new();

    [BindProperty]
    public UpdateSupplierDto EditingSupplier { get; set; } = new();
}
