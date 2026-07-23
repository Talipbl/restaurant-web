using Microsoft.AspNetCore.Mvc.Rendering;
using Restaurant.Products.Services;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace Restaurant.Recipes.Web.Pages.Recipes;

public class IndexModel : RecipePageModel
{
    public List<SelectListItem> ProductItems { get; set; } = new();

    private readonly IProductsAppService _productsAppService;

    public IndexModel(IProductsAppService productsAppService)
    {
        _productsAppService = productsAppService;
    }

    public async Task OnGetAsync()
    {
        var products = await _productsAppService.GetLookupAsync();

        ProductItems = products
            .Select(p => new SelectListItem { Value = p.Id.ToString(), Text = p.Name })
            .ToList();
    }
}
