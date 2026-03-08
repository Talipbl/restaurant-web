using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using Restaurant.Shared.Dtos;
using Restaurant.Shared.Samples;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace Restaurant.Shared.Web.Pages.Shared.OrganizationUnits;

public class IndexModel : SharedPageModel
{
    [BindProperty]
    public CreateOrganizationUnitDto NewOrganizationUnit { get; set; } = new();

    public List<OrganizationUnitDto> OrganizationUnits { get; set; } = new();

    public List<SelectListItem> ParentOrganizationUnitItems { get; set; } = new();

    private readonly IOrganizationUnitAppService _organizationUnitAppService;

    public IndexModel(IOrganizationUnitAppService organizationUnitAppService)
    {
        _organizationUnitAppService = organizationUnitAppService;
    }

    public async Task OnGetAsync()
    {
        await LoadOrganizationUnitsAsync();
    }

    public async Task<IActionResult> OnPostCreateAsync()
    {
        await _organizationUnitAppService.CreateAsync(NewOrganizationUnit);
        return RedirectToPage();
    }

    public async Task<IActionResult> OnPostDeleteAsync(Guid id)
    {
        await _organizationUnitAppService.DeleteAsync(id);
        return RedirectToPage();
    }

    private async Task LoadOrganizationUnitsAsync()
    {
        var result = await _organizationUnitAppService.GetListAsync(
            new GetOrganizationUnitInput
            {
                MaxResultCount = 1000
            });

        OrganizationUnits = result.Items.ToList();

        ParentOrganizationUnitItems.Add(new SelectListItem { Value = "", Text = "Root" });
        ParentOrganizationUnitItems.AddRange(OrganizationUnits.Select(ou => new SelectListItem
        {
            Value = ou.Id.ToString(),
            Text = ou.DisplayName
        }).ToList());
    }
}
