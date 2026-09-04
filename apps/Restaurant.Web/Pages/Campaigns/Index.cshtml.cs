using Microsoft.AspNetCore.Mvc.Rendering;
using Restaurant.Shared.Samples;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace Restaurant.Products.Web.Pages.Campaigns;

public class IndexModel : ProductPageModel
{
    /// <summary>bkz. REST-185 - Şube kısıtı checkbox'ları için (Menus İLE AYNI desen).</summary>
    public List<SelectListItem> OrganizationUnitItems { get; set; } = new();

    private readonly IOrganizationUnitContextAppService _organizationUnitContextAppService;

    public IndexModel(IOrganizationUnitContextAppService organizationUnitContextAppService)
    {
        _organizationUnitContextAppService = organizationUnitContextAppService;
    }

    public async Task OnGetAsync()
    {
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
