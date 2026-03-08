using Restaurant.Recipes.Localization;
using Volo.Abp.AspNetCore.Mvc.UI.RazorPages;

namespace Restaurant.Recipes.Web.Pages;

/* Inherit your PageModel classes from this class.
 */
public abstract class RecipePageModel : AbpPageModel
{
    protected RecipePageModel()
    {
        LocalizationResourceType = typeof(RecipeResource);
        ObjectMapperContext = typeof(RecipeWebModule);
    }
}
