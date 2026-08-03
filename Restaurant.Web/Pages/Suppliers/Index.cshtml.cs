using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using Restaurant.Inventory.Dtos.SupplierDtos;
using Restaurant.Inventory.Dtos.SupplierIngredientDtos;
using Restaurant.Inventory.Services;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace Restaurant.Inventory.Web.Pages.Suppliers;

public class IndexModel : InventoryPageModel
{
    public List<SelectListItem> IngredientDefinitionItems { get; set; } = new();

    public List<SelectListItem> CurrencyItems { get; } = new()
    {
        new SelectListItem("TRY", "TRY"),
        new SelectListItem("USD", "USD"),
        new SelectListItem("EUR", "EUR")
    };

    [BindProperty]
    public CreateSupplierDto NewSupplier { get; set; } = new();

    [BindProperty]
    public UpdateSupplierDto EditingSupplier { get; set; } = new();

    [BindProperty]
    public CreateSupplierIngredientDto NewPrice { get; set; } = new();

    private readonly IIngredientAppService _ingredientAppService;

    public IndexModel(IIngredientAppService ingredientAppService)
    {
        _ingredientAppService = ingredientAppService;
    }

    public async Task OnGetAsync()
    {
        var definitions = await _ingredientAppService.GetDefinitionLookupAsync();

        IngredientDefinitionItems = definitions
            .Select(d => new SelectListItem { Value = d.Id.ToString(), Text = $"{d.Name} ({d.Code})" })
            .ToList();
    }
}
