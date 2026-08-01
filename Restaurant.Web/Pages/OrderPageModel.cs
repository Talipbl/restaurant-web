using Restaurant.Order.Localization;
using Volo.Abp.AspNetCore.Mvc.UI.RazorPages;

namespace Restaurant.Order.Web.Pages;

public abstract class OrderPageModel : AbpPageModel
{
    protected OrderPageModel()
    {
        LocalizationResourceType = typeof(OrderResource);
    }
}
