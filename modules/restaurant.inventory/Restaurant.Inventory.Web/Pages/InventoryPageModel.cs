using Restaurant.Inventory.Localization;
using Volo.Abp.AspNetCore.Mvc.UI.RazorPages;

namespace Restaurant.Inventory.Web.Pages;

/* Inherit your PageModel classes from this class.
 */
public abstract class InventoryPageModel : AbpPageModel
{
    protected InventoryPageModel()
    {
        LocalizationResourceType = typeof(InventoryResource);
        ObjectMapperContext = typeof(InventoryWebModule);
    }
}
