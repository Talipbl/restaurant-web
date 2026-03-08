using Restaurant.Shared.Localization;
using Volo.Abp.AspNetCore.Mvc.UI.RazorPages;

namespace Restaurant.Shared.Web.Pages;

/* Inherit your PageModel classes from this class.
 */
public abstract class SharedPageModel : AbpPageModel
{
    protected SharedPageModel()
    {
        LocalizationResourceType = typeof(SharedResource);
        ObjectMapperContext = typeof(SharedWebModule);
    }
}
