using System.Threading.Tasks;
using Microsoft.AspNetCore.Mvc;
using Restaurant.Shared.Samples;
using Restaurant.Shared.Samples.Dtos;
using Volo.Abp.AspNetCore.Mvc;

namespace Restaurant.Web.Components.Toolbar.OrganizationUnitSwitch;

public class OrganizationUnitSwitchViewComponent : AbpViewComponent
{
    private readonly IOrganizationUnitContextAppService _organizationUnitContextAppService;

    public OrganizationUnitSwitchViewComponent(IOrganizationUnitContextAppService organizationUnitContextAppService)
    {
        _organizationUnitContextAppService = organizationUnitContextAppService;
    }

    public virtual async Task<IViewComponentResult> InvokeAsync()
    {
        OrganizationUnitContextDto context = await _organizationUnitContextAppService.GetAsync();

        return View("~/Components/Toolbar/OrganizationUnitSwitch/Default.cshtml", context);
    }
}
