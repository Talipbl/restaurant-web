using System.Threading.Tasks;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using Restaurant.Inventory.Localization;
using Restaurant.Inventory.Permissions;
using Volo.Abp.SettingManagement.Web.Pages.SettingManagement;

namespace Restaurant.Web.Settings;

public class InventorySettingPageContributor : SettingPageContributorBase
{
    public InventorySettingPageContributor()
    {
        RequiredPermissions(InventoryPermissions.Settings.Manage);
    }

    public override Task ConfigureAsync(SettingPageCreationContext context)
    {
        var localizer = context.ServiceProvider.GetRequiredService<IStringLocalizer<InventoryResource>>();

        context.Groups.Add(
            new SettingPageGroup(
                "Restaurant.Inventory",
                localizer["InventorySettings"],
                typeof(InventorySettingGroupViewComponent)
            )
        );

        return Task.CompletedTask;
    }
}
