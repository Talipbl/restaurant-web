using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using Restaurant.Inventory.DTOs;
using Restaurant.Inventory.Services;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace Restaurant.Inventory.Web.Pages.StockTransactions;

public class IndexModel : InventoryPageModel
{
    public List<IngredientLookupDto> Ingredients { get; set; } = new();

    public List<SelectListItem> TypeItems { get; } = new()
    {
        new SelectListItem("Alış", "1"),
        new SelectListItem("Satış", "2"),
        new SelectListItem("Düzeltme", "3"),
        new SelectListItem("Fire", "4"),
        new SelectListItem("İade", "5")
    };

    public List<SelectListItem> UnitItems { get; } = new()
    {
        new SelectListItem("Kilogram (kg)", "kg"),
        new SelectListItem("Gram (g)", "g"),
        new SelectListItem("Litre (lt)", "lt"),
        new SelectListItem("Mililitre (ml)", "ml"),
        new SelectListItem("Adet (pcs)", "pcs")
    };

    [BindProperty]
    public CreateStockTransactionDto NewTransaction { get; set; } = new();

    private readonly IIngredientAppService _ingredientAppService;

    public IndexModel(IIngredientAppService ingredientAppService)
    {
        _ingredientAppService = ingredientAppService;
    }

    public async Task OnGetAsync()
    {
        Ingredients = await _ingredientAppService.GetLookupAsync();
    }
}
