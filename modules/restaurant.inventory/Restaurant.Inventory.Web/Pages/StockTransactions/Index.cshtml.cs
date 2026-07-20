using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using Restaurant.Inventory.DTOs;
using Restaurant.Inventory.Services;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace Restaurant.Inventory.Web.Pages.StockTransactions;

public class IndexModel : InventoryPageModel
{
    public List<StockTransactionDto> Transactions { get; set; } = new();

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

    [BindProperty(SupportsGet = true)]
    public Guid? FilterIngredientId { get; set; }

    [BindProperty(SupportsGet = true)]
    public int? FilterType { get; set; }

    [BindProperty(SupportsGet = true)]
    public DateTime? FilterStartDate { get; set; }

    [BindProperty(SupportsGet = true)]
    public DateTime? FilterEndDate { get; set; }

    [BindProperty]
    public CreateStockTransactionDto NewTransaction { get; set; } = new();

    private readonly IStockTransactionAppService _stockTransactionAppService;
    private readonly IIngredientAppService _ingredientAppService;

    public IndexModel(
        IStockTransactionAppService stockTransactionAppService,
        IIngredientAppService ingredientAppService)
    {
        _stockTransactionAppService = stockTransactionAppService;
        _ingredientAppService = ingredientAppService;
    }

    public async Task OnGetAsync()
    {
        await LoadIngredientsAsync();
        await LoadTransactionsAsync();
    }

    public async Task<IActionResult> OnPostCreateAsync()
    {
        ModelState.Clear();
        if (!TryValidateModel(NewTransaction, nameof(NewTransaction)))
        {
            await LoadIngredientsAsync();
            await LoadTransactionsAsync();
            return Page();
        }

        await _stockTransactionAppService.CreateAsync(NewTransaction);
        return RedirectToPage(new { FilterIngredientId, FilterType, FilterStartDate, FilterEndDate });
    }

    private async Task LoadTransactionsAsync()
    {
        var result = await _stockTransactionAppService.GetListAsync(new GetStockTransactionListDto
        {
            MaxResultCount = 1000,
            IngredientId = FilterIngredientId,
            Type = FilterType,
            StartDate = FilterStartDate,
            EndDate = FilterEndDate?.Date.AddDays(1).AddTicks(-1)
        });

        Transactions = result.Items.ToList();
    }

    private async Task LoadIngredientsAsync()
    {
        Ingredients = await _ingredientAppService.GetLookupAsync();
    }
}
