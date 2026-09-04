using Microsoft.AspNetCore.Mvc;
using Restaurant.Shared.Samples;
using Restaurant.Shared.Samples.Dtos;
using System;
using System.Threading.Tasks;

namespace Restaurant.Shared.Web.Pages.Shared;

public class OrganizationUnitSwitchModel : SharedPageModel
{
    private readonly IOrganizationUnitContextAppService _organizationUnitContextAppService;

    public OrganizationUnitSwitchModel(IOrganizationUnitContextAppService organizationUnitContextAppService)
    {
        _organizationUnitContextAppService = organizationUnitContextAppService;
    }

    public IActionResult OnGet()
    {
        return Redirect("~/");
    }

    public async Task<IActionResult> OnPostAsync(Guid organizationUnitId, string returnUrl)
    {
        await _organizationUnitContextAppService.SetCurrentOrganizationUnitAsync(
            new SetCurrentOrganizationUnitDto { OrganizationUnitId = organizationUnitId });

        // Open-redirect koruması: returnUrl sadece bu uygulamaya ait yerel bir yol ise kullanılır.
        if (!string.IsNullOrWhiteSpace(returnUrl) && Url.IsLocalUrl(returnUrl))
        {
            return Redirect(returnUrl);
        }

        return Redirect("~/");
    }
}
