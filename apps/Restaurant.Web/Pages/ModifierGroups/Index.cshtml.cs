using Microsoft.AspNetCore.Mvc.Rendering;
using Restaurant.Inventory.Dtos.IngredientDtos;
using Restaurant.Inventory.Services;
using Restaurant.Shared.Samples;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace Restaurant.Products.Web.Pages.ModifierGroups;

public class IndexModel : ProductPageModel
{
    /// <summary>bkz. REST-183 - opsiyonların reçete-etkisi (IngredientDelta) seçicisi için.</summary>
    public List<IngredientDefinitionLookupDto> Ingredients { get; set; } = new();

    /// <summary>bkz. REST-183b - Şube Fiyatları sub-modalındaki OrganizationUnitId seçici için.</summary>
    public List<SelectListItem> OrganizationUnitItems { get; set; } = new();

    private readonly IIngredientAppService _ingredientAppService;
    private readonly IOrganizationUnitContextAppService _organizationUnitContextAppService;

    public IndexModel(
        IIngredientAppService ingredientAppService,
        IOrganizationUnitContextAppService organizationUnitContextAppService)
    {
        _ingredientAppService = ingredientAppService;
        _organizationUnitContextAppService = organizationUnitContextAppService;
    }

    public async Task OnGetAsync()
    {
        Ingredients = await _ingredientAppService.GetDefinitionLookupAsync();

        var context = await _organizationUnitContextAppService.GetAsync();
        OrganizationUnitItems = context.AccessibleOrganizationUnits
            .Select(ou => new SelectListItem
            {
                Value = ou.Id.ToString(),
                Text = ou.DisplayName
            })
            .ToList();
    }
}
