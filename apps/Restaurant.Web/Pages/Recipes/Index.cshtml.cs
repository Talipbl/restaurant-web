using Microsoft.AspNetCore.Mvc.Rendering;
using Restaurant.Products.Services;
using Restaurant.Shared.Samples;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace Restaurant.Recipes.Web.Pages.Recipes;

public class IndexModel : RecipePageModel
{
    public List<SelectListItem> ProductItems { get; set; } = new();

    public List<SelectListItem> OrganizationUnitItems { get; set; } = new();

    private readonly IProductsAppService _productsAppService;
    private readonly IOrganizationUnitContextAppService _organizationUnitContextAppService;

    public IndexModel(
        IProductsAppService productsAppService,
        IOrganizationUnitContextAppService organizationUnitContextAppService)
    {
        _productsAppService = productsAppService;
        _organizationUnitContextAppService = organizationUnitContextAppService;
    }

    public async Task OnGetAsync()
    {
        var products = await _productsAppService.GetLookupAsync();

        ProductItems = products
            .Select(p => new SelectListItem { Value = p.Id.ToString(), Text = p.Name })
            .ToList();

        var organizationUnitContext = await _organizationUnitContextAppService.GetAsync();
        OrganizationUnitItems = organizationUnitContext.AccessibleOrganizationUnits
            .Select(ou => new SelectListItem { Value = ou.Id.ToString(), Text = ou.DisplayName })
            .ToList();
    }
}
