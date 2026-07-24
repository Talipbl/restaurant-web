using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using Restaurant.Shared.Dtos;
using Restaurant.Shared.Samples;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace Restaurant.Shared.Web.Pages.Shared.OrganizationUnits;

public class IndexModel : SharedPageModel
{
    [BindProperty]
    public CreateOrganizationUnitDto NewOrganizationUnit { get; set; } = new();

    [BindProperty]
    public UpdateOrganizationUnitDto EditingOrganizationUnit { get; set; } = new();

    public List<SelectListItem> ParentOrganizationUnitItems { get; set; } = new();

    private readonly IOrganizationUnitAppService _organizationUnitAppService;

    public IndexModel(IOrganizationUnitAppService organizationUnitAppService)
    {
        _organizationUnitAppService = organizationUnitAppService;
    }

    public async Task OnGetAsync()
    {
        var result = await _organizationUnitAppService.GetListAsync(new GetOrganizationUnitInput
        {
            MaxResultCount = 1000
        });

        ParentOrganizationUnitItems = result.Items
            .OrderBy(ou => ou.Code)
            .Select(ou => new SelectListItem { Value = ou.Id.ToString(), Text = ou.DisplayName })
            .ToList();
    }
}
