using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using Restaurant.Inventory.Dtos.IngredientDtos;
using Restaurant.Inventory.Services;
using Restaurant.Shared.Samples;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace Restaurant.Inventory.Web.Pages.Ingredients;

public class IndexModel : InventoryPageModel
{
    public List<SelectListItem> SupplierItems { get; set; } = new();

    public List<SelectListItem> OrganizationUnitItems { get; set; } = new();

    public List<SelectListItem> BaseUnitItems { get; } = new()
    {
        new SelectListItem("Kilogram (kg)", "kg"),
        new SelectListItem("Gram (g)", "g"),
        new SelectListItem("Litre (lt)", "lt"),
        new SelectListItem("Mililitre (ml)", "ml"),
        new SelectListItem("Adet (pcs)", "pcs")
    };

    public List<SelectListItem> CurrencyItems { get; } = new()
    {
        new SelectListItem("TRY", "TRY"),
        new SelectListItem("USD", "USD"),
        new SelectListItem("EUR", "EUR")
    };

    [BindProperty]
    public CreateIngredientDto NewIngredient { get; set; } = new();

    [BindProperty]
    public UpdateIngredientDto EditingIngredient { get; set; } = new();

    private readonly ISupplierAppService _supplierAppService;
    private readonly IOrganizationUnitContextAppService _organizationUnitContextAppService;

    public IndexModel(
        ISupplierAppService supplierAppService,
        IOrganizationUnitContextAppService organizationUnitContextAppService)
    {
        _supplierAppService = supplierAppService;
        _organizationUnitContextAppService = organizationUnitContextAppService;
    }

    public async Task OnGetAsync()
    {
        await LoadSupplierItemsAsync();
        await LoadOrganizationUnitItemsAsync();
    }

    private async Task LoadSupplierItemsAsync()
    {
        var suppliers = await _supplierAppService.GetLookupAsync();

        SupplierItems = suppliers
            .Select(s => new SelectListItem { Value = s.Id.ToString(), Text = s.Title })
            .ToList();
    }

    private async Task LoadOrganizationUnitItemsAsync()
    {
        var context = await _organizationUnitContextAppService.GetAsync();

        OrganizationUnitItems = context.AccessibleOrganizationUnits
            .Select(ou => new SelectListItem { Value = ou.Id.ToString(), Text = ou.DisplayName })
            .ToList();
    }
}
