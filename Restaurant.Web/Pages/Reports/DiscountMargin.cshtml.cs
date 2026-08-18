using Microsoft.AspNetCore.Mvc.Rendering;
using Restaurant.Shared.Samples;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace Restaurant.Order.Web.Pages.Reports;

public class DiscountMarginModel : OrderPageModel
{
    /// <summary>bkz. REST-185 - rapor için opsiyonel şube filtresi (Menus/Campaigns İLE AYNI desen).</summary>
    public List<SelectListItem> OrganizationUnitItems { get; set; } = new();

    private readonly IOrganizationUnitContextAppService _organizationUnitContextAppService;

    public DiscountMarginModel(IOrganizationUnitContextAppService organizationUnitContextAppService)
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
