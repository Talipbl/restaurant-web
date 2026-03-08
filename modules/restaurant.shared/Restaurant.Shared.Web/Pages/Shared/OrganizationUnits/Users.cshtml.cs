using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.AspNetCore.Mvc.Rendering;
using Restaurant.Shared.Dtos;
using Restaurant.Shared.Samples;
using Restaurant.Shared.Samples.Dtos;
using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using System.Linq;
using System.Threading.Tasks;

namespace Restaurant.Shared.Web.Pages.Shared.OrganizationUnits
{
    public class UsersModel : PageModel
    {
        [BindProperty(SupportsGet = true)]
        public Guid OrganizationUnitId { get; set; }

        public OrganizationUnitDto OrganizationUnit { get; set; }

        public List<OrganizationUnitUserDto> Users { get; set; } = new();

        public List<SelectListItem> AvailableUsers { get; set; } = new();

        [BindProperty]
        [Required]
        public Guid SelectedUserId { get; set; }

        private readonly IOrganizationUnitAppService _organizationUnitAppService;

        public UsersModel(IOrganizationUnitAppService organizationUnitAppService)
        {
            _organizationUnitAppService = organizationUnitAppService;
        }

        public async Task OnGetAsync()
        {
            OrganizationUnit = await _organizationUnitAppService.GetAsync(OrganizationUnitId);
            await LoadUsersAsync();
            await LoadAvailableUsersAsync();
        }

        public async Task<IActionResult> OnPostAddUserAsync()
        {
            await _organizationUnitAppService.AddUserAsync(
                OrganizationUnitId,
                new AddUserToOrganizationUnitDto { UserId = SelectedUserId });

            return RedirectToPage(new { OrganizationUnitId });
        }

        public async Task<IActionResult> OnPostRemoveUserAsync(Guid userId)
        {
            await _organizationUnitAppService.RemoveUserAsync(OrganizationUnitId, userId);
            return RedirectToPage(new { OrganizationUnitId });
        }

        private async Task LoadUsersAsync()
        {
            var result = await _organizationUnitAppService.GetUsersAsync(
                new GetOrganizationUnitUsersInput
                {
                    OrganizationUnitId = OrganizationUnitId,
                    MaxResultCount = 1000
                });

            Users = result.Items.ToList();
        }

        private async Task LoadAvailableUsersAsync()
        {
            var result = await _organizationUnitAppService.GetAvailableUsersAsync(
                new GetOrganizationUnitUsersInput
                {
                    OrganizationUnitId = OrganizationUnitId,
                    MaxResultCount = 1000
                });

            AvailableUsers = result.Items
                .Select(u => new SelectListItem
                {
                    Value = u.Id.ToString(),
                    Text = $"{u.UserName} ({u.Name} {u.Surname})"
                })
                .ToList();
        }
    }
}
