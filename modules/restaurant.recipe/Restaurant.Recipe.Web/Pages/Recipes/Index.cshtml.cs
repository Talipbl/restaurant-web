using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using Restaurant.Products.Services;
using Restaurant.Recipes.Dtos;
using Restaurant.Recipes.Services;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace Restaurant.Recipes.Web.Pages.Recipes;

public class IndexModel : RecipePageModel
{
    public List<RecipeDto> Recipes { get; set; } = new();

    public List<SelectListItem> ProductItems { get; set; } = new();

    [BindProperty(SupportsGet = true)]
    public string Filter { get; set; }

    [BindProperty(SupportsGet = true)]
    public Guid? FilterProductId { get; set; }

    [BindProperty(SupportsGet = true)]
    public bool? FilterIsActive { get; set; }

    private readonly IRecipeAppService _recipeAppService;
    private readonly IProductsAppService _productsAppService;

    public IndexModel(IRecipeAppService recipeAppService, IProductsAppService productsAppService)
    {
        _recipeAppService = recipeAppService;
        _productsAppService = productsAppService;
    }

    public async Task OnGetAsync()
    {
        await LoadProductItemsAsync();
        await LoadRecipesAsync();
    }

    public async Task<IActionResult> OnPostDeleteAsync(Guid id)
    {
        await _recipeAppService.DeleteAsync(id);
        return RedirectToPage(new { Filter, FilterProductId, FilterIsActive });
    }

    public async Task<IActionResult> OnPostActivateAsync(Guid id)
    {
        await _recipeAppService.ActivateAsync(id);
        return RedirectToPage(new { Filter, FilterProductId, FilterIsActive });
    }

    public async Task<IActionResult> OnPostDeactivateAsync(Guid id)
    {
        await _recipeAppService.DeactivateAsync(id);
        return RedirectToPage(new { Filter, FilterProductId, FilterIsActive });
    }

    private async Task LoadRecipesAsync()
    {
        var result = await _recipeAppService.GetListAsync(new GetRecipeListDto
        {
            MaxResultCount = 1000,
            Filter = Filter,
            ProductId = FilterProductId,
            IsActive = FilterIsActive
        });

        Recipes = result.Items.ToList();
    }

    private async Task LoadProductItemsAsync()
    {
        var products = await _productsAppService.GetLookupAsync();

        ProductItems = products
            .Select(p => new SelectListItem { Value = p.Id.ToString(), Text = p.Name })
            .ToList();
    }
}
