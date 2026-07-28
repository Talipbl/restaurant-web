using System.Threading.Tasks;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using Restaurant.Products.Localization;
using Restaurant.Products.Permissions;
using Volo.Abp.SettingManagement.Web.Pages.SettingManagement;

namespace Restaurant.Web.Settings;

public class ProductSettingPageContributor : SettingPageContributorBase
{
    public ProductSettingPageContributor()
    {
        RequiredPermissions(ProductPermissions.Settings.Manage);
    }

    public override Task ConfigureAsync(SettingPageCreationContext context)
    {
        var localizer = context.ServiceProvider.GetRequiredService<IStringLocalizer<ProductResource>>();

        context.Groups.Add(
            new SettingPageGroup(
                "Restaurant.Product",
                localizer["ProductSettings"],
                typeof(ProductSettingGroupViewComponent)
            )
        );

        return Task.CompletedTask;
    }
}
