using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using Restaurant.Inventory.Dtos.PurchaseOrderDtos;
using Restaurant.Inventory.Services;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace Restaurant.Inventory.Web.Pages.PurchaseOrders;

public class IndexModel : InventoryPageModel
{
    public List<SelectListItem> SupplierItems { get; set; } = new();

    [BindProperty]
    public CreatePurchaseOrderDto NewPurchaseOrder { get; set; } = new();

    private readonly ISupplierAppService _supplierAppService;

    public IndexModel(ISupplierAppService supplierAppService)
    {
        _supplierAppService = supplierAppService;
    }

    public async Task OnGetAsync()
    {
        var suppliers = await _supplierAppService.GetLookupAsync();

        SupplierItems = suppliers
            .Select(s => new SelectListItem { Value = s.Id.ToString(), Text = s.Title })
            .ToList();
    }
}
