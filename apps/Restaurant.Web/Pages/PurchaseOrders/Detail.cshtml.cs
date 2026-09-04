using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using Restaurant.Inventory.Services;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace Restaurant.Inventory.Web.Pages.PurchaseOrders;

public class DetailModel : InventoryPageModel
{
    [BindProperty(SupportsGet = true)]
    public Guid Id { get; set; }

    public List<SelectListItem> IngredientDefinitionItems { get; set; } = new();

    public List<SelectListItem> CurrencyItems { get; } = new()
    {
        new SelectListItem("TRY", "TRY"),
        new SelectListItem("USD", "USD"),
        new SelectListItem("EUR", "EUR")
    };

    private readonly IIngredientAppService _ingredientAppService;

    public DetailModel(IIngredientAppService ingredientAppService)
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
